using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace DeskPilot.Installer;

public sealed class ShellRegistration(string registryPath, string shortcutPath, string version) : IInstallationIntegration
{
    private static readonly string[] Names = ["DisplayName", "DisplayVersion", "Publisher", "InstallLocation", "DisplayIcon", "UninstallString", "NoModify", "NoRepair"];
    private readonly Dictionary<string, (object Value, RegistryValueKind Kind)> _previous = [];
    private byte[]? _previousShortcut;
    private bool _hadKey, _snapshotTaken;

    public void Apply(string directory)
    {
        if (_snapshotTaken) throw new InvalidOperationException("Shell registration has already been applied.");
        directory = Path.GetFullPath(directory);
        if (File.Exists(shortcutPath))
        {
            if (File.GetAttributes(shortcutPath).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Start-menu shortcut cannot be a link or junction.");
            WithShortcut(shortcut =>
            {
                string target = shortcut.TargetPath;
                if (string.IsNullOrWhiteSpace(target) || !string.Equals(Path.GetFullPath(target), Path.Combine(directory, "DeskPilot.exe"), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("An unrelated start-menu shortcut blocks installation.");
            });
            _previousShortcut = File.ReadAllBytes(shortcutPath);
        }
        using (var key = Registry.CurrentUser.OpenSubKey(registryPath))
        {
            _hadKey = key is not null;
            foreach (var name in Names)
                if (key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is object value)
                    _previous[name] = (value, key.GetValueKind(name));
        }
        _snapshotTaken = true;
        using (var key = Registry.CurrentUser.CreateSubKey(registryPath))
        {
            key.SetValue("DisplayName", "DeskPilot");
            key.SetValue("DisplayVersion", version);
            key.SetValue("Publisher", "DeskPilot");
            key.SetValue("InstallLocation", directory);
            key.SetValue("DisplayIcon", Path.Combine(directory, "DeskPilot.exe"));
            key.SetValue("UninstallString", "\"" + Path.Combine(directory, "DeskPilot.Uninstall.exe") + "\" --uninstall");
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
        }
        WithShortcut(shortcut =>
        {
            shortcut.TargetPath = Path.Combine(directory, "DeskPilot.exe");
            shortcut.WorkingDirectory = directory;
            shortcut.Save();
        });
    }

    public void Rollback()
    {
        if (!_snapshotTaken) return;
        var errors = new List<Exception>();
        try
        {
            if (_previousShortcut is null) File.Delete(shortcutPath);
            else File.WriteAllBytes(shortcutPath, _previousShortcut);
        }
        catch (Exception failure) { errors.Add(failure); }
        try
        {
            bool empty;
            using (var key = Registry.CurrentUser.CreateSubKey(registryPath))
            {
                foreach (var name in Names)
                    if (_previous.TryGetValue(name, out var prior)) key.SetValue(name, prior.Value, prior.Kind);
                    else key.DeleteValue(name, false);
                empty = key.ValueCount == 0 && key.SubKeyCount == 0;
            }
            if (!_hadKey && empty) Registry.CurrentUser.DeleteSubKey(registryPath, false);
        }
        catch (Exception failure) { errors.Add(failure); }
        if (errors.Count > 0) throw new AggregateException("Shell registration compensation failed.", errors);
        _snapshotTaken = false;
    }

    private void WithShortcut(Action<dynamic> action)
    {
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(Path.GetFullPath(shortcutPath));
            action(shortcut);
        }
        finally
        {
            if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }
    }
}
