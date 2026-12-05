using System.ComponentModel;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.ViewModels;

public sealed class FileWorkspaceViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool _isLoading;
    public bool IsLoading
    {
        get => _isLoading;
        set { if(_isLoading==value)return; _isLoading=value;PropertyChanged?.Invoke(this,new(nameof(IsLoading))); }
    }
    // Display only: identity, search, opening and persistence continue to use the original path/name.
    public static bool IsShortcut(FileEntry entry) => entry.Kind is FileSystemEntryKind.File or FileSystemEntryKind.Shortcut &&
        (Path.GetExtension(entry.Name).Equals(".lnk", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(entry.Name).Equals(".url", StringComparison.OrdinalIgnoreCase));
    public static string DisplayName(FileEntry entry) => IsShortcut(entry) && entry.Name.Length > 4 ? Path.GetFileNameWithoutExtension(entry.Name) : entry.Name;

    public FileViewState View { get; private set; } = new();
    public void Restore(FileViewState? view)
    {
        View = view ?? new();
        PropertyChanged?.Invoke(this, new(nameof(View)));
    }
    public static bool IsVisible(WorkbenchState state, Guid id)
    {
        return state.Zones.Any(z => z.Id == id && z.IsVisible) && state.ActiveProfile.ZoneIds.Contains(id);
    }
    public static DesktopZone[] VisibleZones(WorkbenchState state)
    {
        var zones=state.Zones.ToDictionary(z=>z.Id);
        return state.ActiveProfile.ZoneIds.Distinct().Where(id=>zones.TryGetValue(id,out var zone)&&zone.IsVisible).Select(id=>zones[id]).ToArray();
    }
    public DisplayFile[] Filter(WorkbenchState state, IEnumerable<DisplayFile> files, Guid? zone, bool ungrouped, string query, string type, string? tag)
    {
        var memberships = state.Memberships.ToDictionary(m => m.FilePath, m => m.ZoneId);
        return files.Select(f => memberships.TryGetValue(f.Entry.Path, out var id) ? f with { ZoneId = id } : f)
            .Where(f => f.ZoneId is null || IsVisible(state, f.ZoneId.Value))
            .Where(f => zone is null || f.ZoneId == zone)
            .Where(f => !ungrouped || f.ZoneId is null || f.ZoneId == DefaultFileCategories.ZoneId("未分类"))
            .Where(f => FileWorkspaceService.MatchesType(f.Entry, type) && (tag is null || f.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)))
            .Where(f => string.IsNullOrWhiteSpace(query) || f.Entry.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || f.Entry.Path.Value.Contains(query, StringComparison.OrdinalIgnoreCase) || f.Tags.Any(t => t.Contains(query,StringComparison.CurrentCultureIgnoreCase)))
            .ToArray();
    }
    public static DisplayFile[] Sort(WorkbenchState state, IEnumerable<DisplayFile> files, string sort)
    {
        var positions = sort == "custom" ? state.Memberships.ToDictionary(m => m.FilePath, m => m.X) : null;
        return (sort switch
        {
        "modified" => files.OrderByDescending(f => f.Entry.LastModifiedAt),
        "type" => files.OrderBy(f => Path.GetExtension(f.Entry.Name)).ThenBy(f => f.Entry.Name),
        "custom" => files.OrderBy(f => positions!.GetValueOrDefault(f.Entry.Path, double.MaxValue)).ThenBy(f => f.Entry.Name),
        _ => files.OrderBy(f => f.Entry.Kind != FileSystemEntryKind.Directory).ThenBy(f => f.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
        }).ToArray();
    }
}
