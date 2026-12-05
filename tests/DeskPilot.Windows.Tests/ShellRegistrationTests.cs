using DeskPilot.Installer;
using Microsoft.Win32;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class ShellRegistrationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotShellRegistration", Guid.NewGuid().ToString("N"));
    private readonly string _registryPath = @"Software\DeskPilot.Tests\Install\" + Guid.NewGuid().ToString("N");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegistrationRollback_RestoresPriorShortcutAndRegistryValues(bool existing)
    {
        Directory.CreateDirectory(_directory);
        var link = Path.Combine(_directory, "DeskPilot.lnk");
        byte[]? originalLink = null;
        if (existing)
        {
            using var key = Registry.CurrentUser.CreateSubKey(_registryPath);
            key.SetValue("DisplayVersion", "old");
            key.SetValue("Unrelated", "keep");
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            object shortcut = ((dynamic)shell).CreateShortcut(link);
            try
            {
                ((dynamic)shortcut).TargetPath = Path.Combine(_directory, "DeskPilot.exe");
                ((dynamic)shortcut).Description = "original shortcut";
                ((dynamic)shortcut).Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
            originalLink = File.ReadAllBytes(link);
        }

        var registration = new ShellRegistration(_registryPath, link, "new");
        registration.Apply(_directory);
        using (var applied = Registry.CurrentUser.OpenSubKey(_registryPath))
        {
            Assert.NotNull(applied);
            Assert.Equal("new", applied.GetValue("DisplayVersion"));
        }
        Assert.True(File.Exists(link));
        registration.Rollback();
        using var restored = Registry.CurrentUser.OpenSubKey(_registryPath);
        if (existing)
        {
            Assert.Equal("old", restored!.GetValue("DisplayVersion"));
            Assert.Equal("keep", restored.GetValue("Unrelated"));
            Assert.Null(restored.GetValue("DisplayName"));
            Assert.Equal(originalLink, File.ReadAllBytes(link));
        }
        else
        {
            Assert.Null(restored);
            Assert.False(File.Exists(link));
        }
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_registryPath, false);
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
