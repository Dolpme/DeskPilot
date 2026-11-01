using Xunit;
using DeskPilot.Core.Files;
using DeskPilot.Windows;
using System.Security.Cryptography;

namespace DeskPilot.Windows.Tests;

public sealed class WindowsCatalogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    [Fact]
    public async Task Portal_ReadsOriginalFolderWithoutCopyingOrChangingContents()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "报告.txt");
        await File.WriteAllTextAsync(path, "content");
        Directory.CreateDirectory(Path.Combine(_dir, "子目录"));
        var before = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var result = await new WindowsFileCatalog().EnumerateAsync(_dir);
        Assert.Empty(result.Warnings);
        Assert.Equal(2, result.Entries.Length);
        Assert.Contains(result.Entries, f => f.Name == "报告.txt" && f.Kind == FileSystemEntryKind.File && f.SizeBytes == 7);
        Assert.Equal(before, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        Assert.Equal(2, Directory.GetFileSystemEntries(_dir).Length);
    }
    [Fact]
    public async Task UnavailableFolder_ReturnsWarningRatherThanEmptySuccess()
    {
        var result = await new WindowsFileCatalog().EnumerateAsync(Path.Combine(_dir, "missing"));
        Assert.Empty(result.Entries);
        Assert.NotEmpty(result.Warnings);
    }
    [Fact] public void Inspect_RejectsRelativePath() => Assert.Throws<ArgumentException>(() => new WindowsFileCatalog().Inspect("relative.txt"));
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
