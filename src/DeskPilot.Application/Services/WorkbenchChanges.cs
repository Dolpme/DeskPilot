using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Services;

[Flags]
public enum WorkbenchArea { None = 0, Files = 1, Tasks = 2, Notes = 4, Dock = 8, Layout = 16, Preferences = 32, All = 63 }
public sealed class WorkbenchChangedEventArgs(WorkbenchArea areas) : EventArgs
{
    public WorkbenchArea Areas { get; } = areas;
    public bool Includes(WorkbenchArea area) => (Areas & area) != 0;
}

internal static class WorkbenchChanges
{
    public static WorkbenchArea Between(WorkbenchState a, WorkbenchState b)
    {
        var areas = WorkbenchArea.None;
        var oldProfile = a.Document.Profiles.FirstOrDefault(p => p.Id == a.Document.ActiveProfileId);
        var newProfile = b.Document.Profiles.FirstOrDefault(p => p.Id == b.Document.ActiveProfileId);
        if (oldProfile is null || newProfile is null || oldProfile.Id != newProfile.Id || oldProfile.FileView != newProfile.FileView
            || !oldProfile.ZoneIds.SequenceEqual(newProfile.ZoneIds)
            || !oldProfile.Widgets.Where(w => w.ZoneId.HasValue).Select(w => (w.ZoneId, w.IsVisible)).SequenceEqual(newProfile.Widgets.Where(w => w.ZoneId.HasValue).Select(w => (w.ZoneId, w.IsVisible)))) areas |= WorkbenchArea.Files;
        if (a.Zones != b.Zones || a.Rules != b.Rules || a.Memberships != b.Memberships || a.Document.ZoneOptions != b.Document.ZoneOptions || a.Document.FileLabels != b.Document.FileLabels || a.Document.ReferencedFiles != b.Document.ReferencedFiles || a.Document.AutoClassify != b.Document.AutoClassify) areas |= WorkbenchArea.Files;
        if (a.Tasks != b.Tasks || a.Document.TaskDetails != b.Document.TaskDetails || a.Document.Lists != b.Document.Lists || a.Document.History != b.Document.History) areas |= WorkbenchArea.Tasks;
        if (a.Document.Notes != b.Document.Notes) areas |= WorkbenchArea.Notes;
        if (a.Document.Launchers != b.Document.Launchers) areas |= WorkbenchArea.Dock;
        if (a.Document.Profiles != b.Document.Profiles || a.Document.ActiveProfileId != b.Document.ActiveProfileId) areas |= WorkbenchArea.Layout;
        if (a.Document.Hotkey != b.Document.Hotkey || a.Document.StartupEnabled != b.Document.StartupEnabled || a.Document.ShowClock != b.Document.ShowClock || a.Document.ReducedMotion != b.Document.ReducedMotion || a.Document.RemindersEnabled != b.Document.RemindersEnabled) areas |= WorkbenchArea.Preferences;
        return areas;
    }
}
