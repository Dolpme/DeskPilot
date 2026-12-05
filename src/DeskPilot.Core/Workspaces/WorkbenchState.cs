using DeskPilot.Core.Files;
using DeskPilot.Core.Tasks;

namespace DeskPilot.Core.Workspaces;

public enum WindowLayer
{
    Normal, Topmost, Desktop, DesktopEmbedded
}
public sealed record WidgetState(Guid Id, WidgetKind Kind, double X, double Y, double Width, double Height,
    bool IsVisible = true, bool IsLocked = false, bool IsCollapsed = false, double Opacity = 0.95,
    WindowLayer Layer = WindowLayer.Normal, string? DisplayId = null, Guid? ZoneId = null, Guid? NoteId = null);
public sealed record WorkspaceProfile(Guid Id, string Name, WorkspaceMode Mode, string Theme,
    double Opacity, WidgetState[] Widgets, Guid[] ZoneIds, bool AutoClassify = false, WidgetState? UnifiedWindow = null, FileViewState? FileView = null,
    TaskViewState? TaskView = null, NoteViewState? NoteView = null);
public sealed record TaskViewState(string View = "Inbox", Guid? ListId = null, string Search = "", string? Tag = null);
public sealed record NoteViewState(Guid? SelectedNoteId = null, bool ShowHidden = false);
public sealed record FileViewState(string Mode = "grouped", Guid? SelectedZoneId = null, string Search = "", string Type = "全部类型", string? Tag = null, Guid[]? CollapsedZoneIds = null, bool UnassignedOnly = false);
public sealed record FileMigrationConflict(string Path, Guid SelectedZoneId, Guid[] CandidateZoneIds, string Reason);
public sealed record FileMigrationRecord(DateTimeOffset AppliedAt, Dictionary<Guid, Guid> ZoneMap, FileMigrationConflict[] Conflicts);
public sealed record TaskList(Guid Id, string Name, string Color = "#DE936F");
public sealed record Subtask(Guid Id, string Title, bool IsCompleted = false);
public sealed record TaskDetails(Guid TaskId, string[] Tags, Subtask[] Subtasks, Guid? SeriesId = null,
    Guid? NextTaskId = null, DateTimeOffset? LastRemindedFor = null, DateTimeOffset? RecurrenceAnchor = null);
public sealed record CompletionRecord(Guid Id, Guid TaskId, string Title, DateTimeOffset OccurredAt, bool IsCompleted);
public sealed record StickyNote(Guid Id, string Title, string Text, string Color, DateTimeOffset UpdatedAt, bool IsHidden = false);
public sealed record Launcher(Guid Id, string Name, string Target, string? IconPath = null);
public sealed record ZoneOptions(Guid ZoneId, string? FolderPath = null, string[]? Tags = null, int Columns = 3, string Sort = "name");
public sealed record FileLabels(string Path, string[] Tags);
public sealed record FileIdentityReference(string Path, string Identity);

public sealed record WorkbenchDocument
{
    public int Version { get; init; } = 2;
    public int DefaultRulesVersion { get; init; }
    public bool AutoClassify { get; init; } = true;
    public FileMigrationRecord? FileMigration { get; init; }
    public Guid ActiveProfileId
    {
        get; init;
    }
    public WorkspaceProfile[] Profiles { get; init; } = [];
    public TaskList[] Lists { get; init; } = [];
    public TaskDetails[] TaskDetails { get; init; } = [];
    public CompletionRecord[] History { get; init; } = [];
    public StickyNote[] Notes { get; init; } = [];
    public Launcher[] Launchers { get; init; } = [];
    public ZoneOptions[] ZoneOptions { get; init; } = [];
    public FileLabels[] FileLabels { get; init; } = [];
    public string[] ReferencedFiles { get; init; } = [];
    public FileIdentityReference[] FileIdentities { get; init; } = [];
    public bool StartupEnabled
    {
        get; init;
    }
    public bool RemindersEnabled { get; init; } = true;
    public bool ShowClock { get; init; } = true;
    public bool ReducedMotion
    {
        get; init;
    }
    public string Hotkey { get; init; } = "Ctrl+Alt+Space";
}

public sealed record WorkbenchState(TaskItem[] Tasks, DesktopZone[] Zones, VisualMembership[] Memberships,
    ClassificationRule[] Rules, WorkbenchDocument Document)
{
    public WorkspaceProfile ActiveProfile => Document.Profiles.First(p => p.Id == Document.ActiveProfileId);
    public static WorkbenchState Empty => new([], [], [], [], new());
    public void Validate()
    {
        static void Require(bool value, string message)
        {
            if (!value)
                throw new ArgumentException(message);
        }
        static bool Unique(IEnumerable<Guid> ids)
        {
            var a = ids.ToArray();
            return a.All(i => i != Guid.Empty) && a.Distinct().Count() == a.Length;
        }
        Require(Document.Version is 1 or 2, "Unsupported workspace document version.");
        Require(Unique(Tasks.Select(t => t.Id)) && Unique(Zones.Select(z => z.Id)) && Unique(Rules.Select(r => r.Id)), "Duplicate or empty entity ids.");
        Require(Document.Profiles.Length > 0 && Unique(Document.Profiles.Select(p => p.Id)) && Document.Profiles.Any(p => p.Id == Document.ActiveProfileId), "Invalid active workspace.");
        var zones = Zones.Select(z => z.Id).ToHashSet();
        Require(Memberships.Select(m => m.FilePath).Distinct().Count() == Memberships.Length && Memberships.All(m => zones.Contains(m.ZoneId)), "Invalid visual membership.");
        Require(Rules.All(r => zones.Contains(r.TargetZoneId)), "Invalid rule zone.");
        Require(Document.ReferencedFiles.All(Path.IsPathFullyQualified)
            && Document.ReferencedFiles.Select(NormalizedPath.From).Distinct().Count() == Document.ReferencedFiles.Length, "Invalid or duplicate file references.");
        Require(Document.FileIdentities.All(r => Path.IsPathFullyQualified(r.Path) && !string.IsNullOrWhiteSpace(r.Identity)), "Invalid file identity reference.");
        Require(Document.FileIdentities.Select(r => NormalizedPath.From(r.Path)).Distinct().Count() == Document.FileIdentities.Length, "Duplicate file identity paths.");
        foreach (var profile in Document.Profiles)
        {
            Require(!string.IsNullOrWhiteSpace(profile.Name) && Enum.IsDefined(profile.Mode) && profile.Theme is "dark" or "light" or "system", "Invalid workspace theme or name.");
            Require(double.IsFinite(profile.Opacity) && profile.Opacity is >= 0.35 and <= 1 && profile.ZoneIds.All(zones.Contains), "Invalid workspace opacity or zone.");
            Require(Unique(profile.Widgets.Select(w => w.Id)), "Duplicate widget ids.");
            foreach (var w in profile.UnifiedWindow is null ? profile.Widgets : profile.Widgets.Append(profile.UnifiedWindow))
                Require(Enum.IsDefined(w.Kind) && Enum.IsDefined(w.Layer) && double.IsFinite(w.X) && double.IsFinite(w.Y)
                    && double.IsFinite(w.Width) && double.IsFinite(w.Height) && w.Width is >= 200 and <= 20000 && w.Height is >= 100 and <= 20000
                    && double.IsFinite(w.Opacity) && w.Opacity is >= 0.35 and <= 1, "Invalid widget geometry or opacity.");
        }
        Require(Unique(Document.Lists.Select(x => x.Id)) && Document.Lists.All(x => !string.IsNullOrWhiteSpace(x.Name)), "Invalid task lists.");
        Require(Unique(Document.Notes.Select(x => x.Id)) && Unique(Document.Launchers.Select(x => x.Id)), "Invalid note or launcher ids.");
        Require(Document.Launchers.All(l => !string.IsNullOrWhiteSpace(l.Name) && !string.IsNullOrWhiteSpace(l.Target) &&
            (Path.IsPathFullyQualified(l.Target) || (Uri.TryCreate(l.Target, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"))), "Launchers require an absolute local path or HTTP(S) URL.");
        Require(Document.ZoneOptions.All(o => zones.Contains(o.ZoneId) && o.Columns is >= 1 and <= 6 && (o.FolderPath is null || Path.IsPathFullyQualified(o.FolderPath))), "Invalid folder portal.");
        Require(Unique(Document.TaskDetails.Select(d => d.TaskId)) && Document.TaskDetails.All(d => Tasks.Any(t => t.Id == d.TaskId) && Unique(d.Subtasks.Select(s => s.Id)) && d.Subtasks.All(s => !string.IsNullOrWhiteSpace(s.Title))), "Invalid task details.");
    }
}
