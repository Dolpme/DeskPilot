using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Files;
using System.Diagnostics;

namespace DeskPilot.Windows;

public sealed class WindowsFileCatalog : IFileCatalog, IDesktopReadAdapter
{
    public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var entries = new List<FileEntry>();
        var warnings = new List<string>();
        var roots = directory is null ? new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) } : [NormalizedPath.From(directory).Value];
        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        entries.Add(Inspect(path));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { warnings.Add(Path.GetFileName(path) + ": " + ex.Message); }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add(root + ": " + ex.Message); }
        }
        return new CatalogResult(entries.DistinctBy(e => e.Path).OrderBy(e => e.Kind != FileSystemEntryKind.Directory).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(), warnings.ToArray());
    }, cancellationToken);
    public FileEntry Inspect(string path)
    {
        var normalized = NormalizedPath.From(path);
        var attributes = File.GetAttributes(normalized.Value);
        if ((attributes & FileAttributes.Directory) != 0)
        {
            var directory = new DirectoryInfo(normalized.Value);
            return FileEntry.Create(normalized.Value, FileSystemEntryKind.Directory, lastModifiedAt: directory.LastWriteTimeUtc);
        }
        var file = new FileInfo(normalized.Value);
        var kind = file.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || file.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase) ? FileSystemEntryKind.Shortcut : FileSystemEntryKind.File;
        return FileEntry.Create(normalized.Value, kind, file.Length, file.LastWriteTimeUtc);
    }
    public Task OpenAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        else
        {
            var normalized = NormalizedPath.From(path);
            if (!File.Exists(normalized.Value) && !Directory.Exists(normalized.Value))
                throw new FileNotFoundException("原始路径当前不可用。", normalized.Value);
            Process.Start(new ProcessStartInfo(normalized.Value) { UseShellExecute = true });
        }
        return Task.CompletedTask;
    }
    public Task RevealAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = NormalizedPath.From(path);
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add("/select,");
        start.ArgumentList.Add(normalized.Value);
        Process.Start(start);
        return Task.CompletedTask;
    }
    public async Task<IReadOnlyList<FileEntry>> EnumerateDesktopEntriesAsync(CancellationToken cancellationToken = default) => (await EnumerateAsync(null, cancellationToken).ConfigureAwait(false)).Entries;
    public Task OpenAsync(NormalizedPath path, CancellationToken cancellationToken = default) => OpenAsync(path.Value, cancellationToken);
}
