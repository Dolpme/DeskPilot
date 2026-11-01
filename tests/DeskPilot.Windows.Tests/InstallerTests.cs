using Xunit;
using DeskPilot.Installer;
using System.IO.Compression;

namespace DeskPilot.Windows.Tests;

public sealed class InstallerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotInstallTests", Guid.NewGuid().ToString("N"));
    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("C:\\escape.txt")]
    [InlineData("/escape.txt")]
    [InlineData("nested/../../escape.txt")]
    public void ArchiveEntry_CannotEscapeInstallation(string entry) => Assert.Throws<InvalidDataException>(() => Installation.ResolveEntry(_dir, entry));
    [Fact]
    public void InstallUpgradeAndUninstall_PreserveUnknownFiles()
    {
        Directory.CreateDirectory(_dir);
        var engine = new Installation();
        using var payload = new MemoryStream();
        using (var archive = new ZipArchive(payload, ZipArchiveMode.Create, true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("DeskPilot.exe").Open());
            writer.Write("payload");
        }
        payload.Position = 0;
        var installer = Path.Combine(_dir, "installer.bin");
        File.WriteAllText(installer, "installer");
        var target = Path.Combine(_dir, "app");
        engine.Install(payload, target, installer);
        File.WriteAllText(Path.Combine(target, "personal.txt"), "keep");
        payload.Position = 0;
        engine.Install(payload, target, installer);
        engine.Uninstall(target);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(target, "personal.txt")));
        Assert.False(File.Exists(Path.Combine(target, "DeskPilot.exe")));
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
