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
        using(var receipt=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(target,"deskpilot-install.json"))))
            Assert.Equal(typeof(Installation).Assembly.GetName().Version!.ToString(3),receipt.RootElement.GetProperty("Version").GetString());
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
    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("missing-executable.txt")]
    public void InvalidPayload_DoesNotLeaveStagingDirectories(string entry)
    {
        Directory.CreateDirectory(_dir);
        using var payload = new MemoryStream();
        using(var zip = new ZipArchive(payload, ZipArchiveMode.Create, true))
        using(var writer = new StreamWriter(zip.CreateEntry(entry).Open())) writer.Write("invalid payload fixture");
        payload.Position = 0;
        var target = Path.Combine(_dir, "app");
        Assert.Throws<InvalidDataException>(() => new Installation().Install(payload, target, "unused"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        Assert.False(File.Exists(Path.Combine(_dir, "escape.txt")));
    }
    [Fact]
    public void UpgradeCommitFailure_RollsBackPayloadAndReceiptAndCleansTemporaryData()
    {
        Directory.CreateDirectory(_dir);
        var installer = Path.Combine(_dir, "installer.bin");
        File.WriteAllText(installer, "installer fixture");
        static MemoryStream Payload(string text)
        {
            var stream = new MemoryStream();
            using(var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            using(var writer = new StreamWriter(zip.CreateEntry("DeskPilot.exe").Open())) writer.Write(text);
            stream.Position = 0;
            return stream;
        }
        var target = Path.Combine(_dir, "app");
        var engine = new Installation();
        using(var first = Payload("original")) engine.Install(first, target, installer);
        var receiptPath = Path.Combine(target, "deskpilot-install.json");
        var receipt = File.ReadAllBytes(receiptPath);
        var integration = new FailingIntegration(false);
        using(var lockedReceipt = new FileStream(receiptPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        using(var next = Payload("upgrade"))
        {
            var failure = Record.Exception(() => engine.Install(next, target, installer, integration));
            Assert.True(failure is IOException or UnauthorizedAccessException, "Locked receipt must reject commit.");
        }
        Assert.Equal("original", File.ReadAllText(Path.Combine(target, "DeskPilot.exe")));
        Assert.Equal(receipt, File.ReadAllBytes(receiptPath));
        Assert.True(integration.RolledBack);
        Assert.Empty(Directory.EnumerateDirectories(target, ".install-*"));
        Assert.Empty(Directory.EnumerateDirectories(target, ".rollback-*"));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UninstallShortcut_DeletesOnlyExactOwnedTarget(bool owned)
    {
        Directory.CreateDirectory(_dir);
        var target = Path.Combine(_dir, "app", "DeskPilot.exe");
        var link = Path.Combine(_dir, "DeskPilot.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic shortcut = shell.CreateShortcut(link);
        try
        {
            shortcut.TargetPath = owned ? target : Path.Combine(_dir, "other", "DeskPilot.exe");
            shortcut.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
        Assert.Equal(owned, Installation.RemoveShortcutIfOwned(link, target));
        Assert.Equal(!owned, File.Exists(link));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShellRegistrationFailure_RollsBackNewOrUpgradedFilesAndPreservesTheReceipt(bool upgrade)
    {
        Directory.CreateDirectory(_dir);
        var installer = Path.Combine(_dir, "installer.bin");
        File.WriteAllText(installer, "installer fixture");
        static MemoryStream Payload(string text)
        {
            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            using (var writer = new StreamWriter(zip.CreateEntry("DeskPilot.exe").Open())) writer.Write(text);
            stream.Position = 0;
            return stream;
        }
        var target = Path.Combine(_dir, "app");
        var engine = new Installation();
        byte[]? receipt = null;
        if (upgrade)
        {
            using var original = Payload("original");
            engine.Install(original, target, installer);
            receipt = File.ReadAllBytes(Path.Combine(target, "deskpilot-install.json"));
        }
        var integration = new FailingIntegration();
        using var payload = Payload("new payload");
        Assert.Throws<IOException>(() => engine.Install(payload, target, installer, integration));
        Assert.True(integration.RolledBack);
        if (upgrade)
        {
            Assert.Equal("original", File.ReadAllText(Path.Combine(target, "DeskPilot.exe")));
            Assert.Equal(receipt, File.ReadAllBytes(Path.Combine(target, "deskpilot-install.json")));
        }
        else Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        Assert.Empty(Directory.EnumerateDirectories(target, ".install-*"));
        Assert.Empty(Directory.EnumerateDirectories(target, ".rollback-*"));
    }

    private sealed class FailingIntegration(bool fail = true) : IInstallationIntegration
    {
        public bool RolledBack { get; private set; }
        public void Apply(string directory) { if (fail) throw new IOException("shell registration failed"); }
        public void Rollback() => RolledBack = true;
    }
}
