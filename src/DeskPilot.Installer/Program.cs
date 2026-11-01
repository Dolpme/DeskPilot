using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace DeskPilot.Installer;

internal static class Program
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskPilot";
    [STAThread]
    private static int Main(string[] args)
    {
        var invokedUninstaller = string.Equals(Path.GetFileName(Environment.ProcessPath), "DeskPilot.Uninstall.exe", StringComparison.OrdinalIgnoreCase);
        var directory = invokedUninstaller ? Path.GetDirectoryName(Environment.ProcessPath!)! : Installation.DefaultDirectory;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--install-dir" && i + 1 < args.Length)
                directory = Path.GetFullPath(args[++i]);
        }
        var quiet = args.Contains("--quiet");
        var uninstall = args.Contains("--uninstall") || invokedUninstaller;
        var shell = !args.Contains("--no-shell");
        try
        {
            if (!quiet && MessageBox.Show(uninstall ? "卸载 DeskPilot？个人数据库、备份和原始文件将保留。" : "安装 DeskPilot 1.0 到：\n" + directory + "\n\n关闭正在运行的 DeskPilot 后继续。", "DeskPilot 安装程序", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return 0;
            if (uninstall && Environment.ProcessPath!.StartsWith(Path.GetFullPath(directory).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                var temporary = Path.Combine(Path.GetTempPath(), "DeskPilot-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(Environment.ProcessPath, temporary);
                var cleanup = new ProcessStartInfo(temporary) { UseShellExecute = false, ArgumentList = { "--uninstall", "--quiet", "--install-dir", directory, "--wait-for", Environment.ProcessId.ToString() } };
                if (!shell)
                    cleanup.ArgumentList.Add("--no-shell");
                Process.Start(cleanup);
                return 0;
            }
            var waitIndex = Array.IndexOf(args, "--wait-for");
            if (waitIndex >= 0 && waitIndex + 1 < args.Length && int.TryParse(args[waitIndex + 1], out var parentId))
                try
                {
                    Process.GetProcessById(parentId).WaitForExit(15000);
                }
                catch (ArgumentException) { }
            var installation = new Installation();
            if (uninstall)
            {
                installation.Uninstall(directory);
                if (shell)
                {
                    bool owned;
                    using (var registration = Registry.CurrentUser.OpenSubKey(RegistryPath))
                        owned = string.Equals(registration?.GetValue("InstallLocation") as string, Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase);
                    if (owned)
                        Registry.CurrentUser.DeleteSubKeyTree(RegistryPath, false);
                    Installation.RemoveShortcutIfOwned(ShortcutPath(), Path.Combine(directory, "DeskPilot.exe"));
                    using var startup = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                    if (startup?.GetValue("DeskPilot") is string command && string.Equals(command, "\"" + Path.Combine(directory, "DeskPilot.exe") + "\" --background", StringComparison.OrdinalIgnoreCase))
                        startup.DeleteValue("DeskPilot", false);
                }
            }
            else
            {
                using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskPilot.Payload.zip") ?? throw new IOException("Installation payload missing. Build with scripts/publish.ps1.");
                installation.Install(payload, directory, Environment.ProcessPath!);
                if (shell)
                {
                    using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
                    key.SetValue("DisplayName", "DeskPilot");
                    key.SetValue("DisplayVersion", "1.0.0");
                    key.SetValue("Publisher", "DeskPilot");
                    key.SetValue("InstallLocation", directory);
                    key.SetValue("DisplayIcon", Path.Combine(directory, "DeskPilot.exe"));
                    key.SetValue("UninstallString", "\"" + Path.Combine(directory, "DeskPilot.Uninstall.exe") + "\" --uninstall");
                    key.SetValue("NoModify", 1);
                    key.SetValue("NoRepair", 1);
                    dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                    dynamic shortcut = ws.CreateShortcut(ShortcutPath());
                    shortcut.TargetPath = Path.Combine(directory, "DeskPilot.exe");
                    shortcut.WorkingDirectory = directory;
                    shortcut.Save();
                    System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
                    System.Runtime.InteropServices.Marshal.FinalReleaseComObject(ws);
                }
            }
            if (!quiet)
                MessageBox.Show(uninstall ? "DeskPilot 已卸载，个人数据已保留。" : "安装完成。请从开始菜单打开 DeskPilot。", "DeskPilot");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "DeskPilot-installer-error.log"), ex.ToString());
            if (!quiet)
                MessageBox.Show(ex.Message, "DeskPilot 安装未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
    private static string ShortcutPath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DeskPilot.lnk");
}
