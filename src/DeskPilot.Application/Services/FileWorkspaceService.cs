using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Files;

namespace DeskPilot.Application.Services;

public sealed record DisplayFile(FileEntry Entry, Guid? ZoneId, bool IsAvailable, string[] Tags);
public sealed class FileWorkspaceService(WorkbenchService workspace, IFileCatalog catalog)
{
    private long _refreshVersion;
    private int _activeRefreshes;
    public bool IsRefreshing => Volatile.Read(ref _activeRefreshes)>0;
    public event EventHandler? RefreshStateChanged;
    public DisplayFile[] Files { get; private set; } = [];
    public string[] Warnings { get; private set; } = [];
    public event EventHandler? Refreshed;
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _activeRefreshes);
        RefreshStateChanged?.Invoke(this,EventArgs.Empty);
        try
        {
        var version = Interlocked.Increment(ref _refreshVersion);
        var state = workspace.State;
        var entries = new Dictionary<NormalizedPath, (FileEntry File, Guid? Portal)>();
        var warnings = new List<string>();
        var desktop = await catalog.EnumerateAsync(null, cancellationToken).ConfigureAwait(false);
        warnings.AddRange(desktop.Warnings);
        foreach (var e in desktop.Entries)
            entries[e.Path] = (e, null);
        foreach (var portal in state.Document.ZoneOptions.Where(o => o.FolderPath is not null))
        {
            var result = await catalog.EnumerateAsync(portal.FolderPath, cancellationToken).ConfigureAwait(false);
            warnings.AddRange(result.Warnings);
            foreach (var e in result.Entries)
                entries[e.Path] = (e, portal.ZoneId);
        }
        var members = state.Memberships.ToDictionary(m => m.FilePath);
        var labels = state.Document.FileLabels.ToDictionary(f => NormalizedPath.From(f.Path), f => f.Tags);
        var resultFiles = new List<DisplayFile>();
        var missingPaths = new HashSet<NormalizedPath>();
        foreach (var path in entries.Keys.Concat(members.Keys).Concat(state.Document.ReferencedFiles.Select(NormalizedPath.From)).Distinct())
        {
            var available = true;
            FileEntry entry;
            if (entries.TryGetValue(path, out var existing))
                entry = existing.File;
            else
            {
                try
                {
                    entry = catalog.Inspect(path.Value);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    entry = new(path, FileSystemEntryKind.Unknown); available = false;
                    if (ex is FileNotFoundException or DirectoryNotFoundException) missingPaths.Add(path);
                }
            }
            resultFiles.Add(new(entry, existing.Portal, available, labels.GetValueOrDefault(path) ?? []));
        }
        bool Current() => version == Interlocked.Read(ref _refreshVersion) && workspace.State.Document.ActiveProfileId == state.Document.ActiveProfileId;
        if (!Current())
            return;
        await workspace.ReconcileFileIdentitiesAsync(resultFiles.Select(f => f.Entry), missingPaths, cancellationToken).ConfigureAwait(false);
        var referenced = workspace.State.Memberships.Select(m => m.FilePath).Concat(workspace.State.Document.ReferencedFiles.Select(NormalizedPath.From)).ToHashSet();
        resultFiles.RemoveAll(f => missingPaths.Contains(f.Entry.Path) && !referenced.Contains(f.Entry.Path));
        if (!Current()) return;
        if (state.Document.AutoClassify)
            await workspace.ApplyClassificationAsync(resultFiles.Select(f => f.Entry), cancellationToken, state.Document.ActiveProfileId).ConfigureAwait(false);
        if (!Current())
            return;
        var latest = workspace.State;
        var latestMembers = latest.Memberships.ToDictionary(m => m.FilePath);
        var latestLabels = latest.Document.FileLabels.ToDictionary(f => NormalizedPath.From(f.Path), f => f.Tags);
        Files = resultFiles.Select(f => f with { ZoneId = latestMembers.TryGetValue(f.Entry.Path, out var m) ? m.ZoneId : f.ZoneId, Tags = latestLabels.GetValueOrDefault(f.Entry.Path) ?? [] })
            .OrderBy(f => f.Entry.Kind != FileSystemEntryKind.Directory).ThenBy(f => f.Entry.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        Warnings = warnings.Distinct().ToArray();
        Refreshed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            Interlocked.Decrement(ref _activeRefreshes);
            RefreshStateChanged?.Invoke(this,EventArgs.Empty);
        }
    }
    public static bool MatchesType(FileEntry entry, string type)
    {
        var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
        return type switch
        {
            "文件夹" => entry.Kind == FileSystemEntryKind.Directory,
            "文档" => entry.Kind == FileSystemEntryKind.File && new[] { ".pdf", ".txt", ".md", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".csv" }.Contains(extension),
            "图像" => new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".svg", ".ico" }.Contains(extension),
            "压缩包" => new[] { ".zip", ".rar", ".7z", ".tar", ".gz" }.Contains(extension),
            "快捷方式" => entry.Kind == FileSystemEntryKind.Shortcut,
            _ => true
        };
    }
}
