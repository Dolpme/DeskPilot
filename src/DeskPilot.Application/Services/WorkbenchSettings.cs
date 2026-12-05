using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Files;

namespace DeskPilot.Application.Services;

public sealed partial class WorkbenchService
{
    public Task SaveSettingsAsync(WorkspaceProfile profile, bool startup, bool reminders, bool clockVisible, bool reducedMotion, string hotkey, CancellationToken cancellationToken = default, bool? autoClassify = null,
        ClassificationRule[]? classificationRules = null, bool restoreMissingDefaultCategories = false)
    {
        // Capture the draft before waiting for the write gate; commit settings and rules together.
        var rules = classificationRules?.ToArray();
        return UpdateAsync(s =>
        {
            var missing = restoreMissingDefaultCategories
                ? DefaultFileCategories.Zones(clock.UtcNow).Where(z => s.Zones.All(existing => existing.Id != z.Id)).ToArray()
                : [];
            var profiles = Upsert(s.Document.Profiles, profile, p => p.Id);
            if (missing.Length > 0)
                profiles = profiles.Select(p => p with { ZoneIds = p.ZoneIds.Concat(missing.Select(z => z.Id)).Distinct().ToArray() }).ToArray();
            return s with
            {
                Zones = missing.Length == 0 ? s.Zones : s.Zones.Concat(missing).ToArray(),
                Rules = rules ?? s.Rules,
                Memberships = rules is null ? s.Memberships : s.Memberships.Where(m => m.Source == AssignmentSource.Manual).ToArray(),
                Document = s.Document with
                {
                    Profiles = profiles, StartupEnabled = startup, RemindersEnabled = reminders,
                    ShowClock = clockVisible, ReducedMotion = reducedMotion, Hotkey = hotkey,
                    AutoClassify = autoClassify ?? s.Document.AutoClassify
                }
            };
        }, cancellationToken);
    }
    public Task SelectProfileAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { ActiveProfileId = id } }, cancellationToken);
    public Task SaveProfileAsync(WorkspaceProfile profile, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Profiles = Upsert(s.Document.Profiles, profile, p => p.Id) } }, cancellationToken);
    public Task SaveWidgetAsync(Guid profileId, WidgetState widget, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Document = s.Document with
        {
            Profiles = s.Document.Profiles.Select(p => p.Id != profileId ? p : p with { Widgets = Upsert(p.Widgets, widget, w => w.Id) }).ToArray()
        }
    }, cancellationToken);
    public Task SetWidgetPlacementAsync(Guid profileId, WindowLayer layer, bool locked, CancellationToken cancellationToken = default)
        => UpdateAsync(s =>
        {
            if (!Enum.IsDefined(layer)) throw new ArgumentOutOfRangeException(nameof(layer));
            var profile = s.Document.Profiles.FirstOrDefault(p => p.Id == profileId)
                ?? throw new KeyNotFoundException("工作空间不存在。");
            var widgets = profile.Widgets.Select(w => w with { Layer = layer, IsLocked = locked }).ToArray();
            if (widgets.SequenceEqual(profile.Widgets)) return s;
            return s with { Document = s.Document with
            {
                Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { Widgets = widgets } : p).ToArray()
            } };
        }, cancellationToken);

    public Task SaveUnifiedGeometryAsync(Guid profileId, WidgetState widget, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { UnifiedWindow = widget } : p).ToArray() } }, cancellationToken);
    public Task SetPreferencesAsync(bool startup, bool reminders, bool clockVisible, bool reducedMotion, string hotkey, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Document = s.Document with
        {
            StartupEnabled = startup,
            RemindersEnabled = reminders,
            ShowClock = clockVisible,
            ReducedMotion = reducedMotion,
            Hotkey = hotkey
        }
    }, cancellationToken);
    public Task DeleteTasksAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var selected = ids.ToHashSet();
        return UpdateAsync(s => s with { Tasks = s.Tasks.Where(t => !selected.Contains(t.Id)).ToArray(), Document = s.Document with { TaskDetails = s.Document.TaskDetails.Where(d => !selected.Contains(d.TaskId)).Select(d => selected.Contains(d.NextTaskId ?? Guid.Empty) ? d with { NextTaskId = null } : d).ToArray() } }, cancellationToken);
    }
    public Task MoveTasksAsync(IEnumerable<Guid> ids, Guid? listId, CancellationToken cancellationToken = default)
    {
        var selected = ids.ToHashSet();
        return UpdateAsync(s =>
        {
            if (listId.HasValue && s.Document.Lists.All(l => l.Id != listId))
                throw new ArgumentException("清单不存在。", nameof(listId));
            return s with { Tasks = s.Tasks.Select(t => !selected.Contains(t.Id) || t.ListId == listId ? t : TaskItem.Restore(t.Id, t.Title, t.Notes, listId, t.Priority, t.DueAt, t.ReminderAt, t.CreatedAt, t.IsCompleted, t.CompletedAt, t.Recurrence)).ToArray() };
        }, cancellationToken);
    }
    public Task SnoozeAsync(Guid id, DateTimeOffset until, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var task = s.Tasks.First(t => t.Id == id);
        var updated = TaskItem.Restore(task.Id, task.Title, task.Notes, task.ListId, task.Priority, task.DueAt, until.ToUniversalTime(), task.CreatedAt, task.IsCompleted, task.CompletedAt, task.Recurrence);
        return s with
        {
            Tasks = Upsert(s.Tasks, updated, t => t.Id),
            Document = s.Document with
            {
                TaskDetails = s.Document.TaskDetails.Select(d => d.TaskId == id ? d with { LastRemindedFor = null } : d).ToArray()
            }
        };
    }, cancellationToken);
    public Task SetSubtaskAsync(Guid taskId, Guid subtaskId, bool completed, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Document = s.Document with
        {
            TaskDetails = s.Document.TaskDetails.Select(d => d.TaskId != taskId ? d : d with { Subtasks = d.Subtasks.Select(st => st.Id != subtaskId ? st : st with { IsCompleted = completed }).ToArray() }).ToArray()
        }
    }, cancellationToken);
    public Task SaveListAsync(TaskList list, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Lists = Upsert(s.Document.Lists, list with { Name = list.Name.Trim() }, l => l.Id) } }, cancellationToken);
    public Task DeleteListAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Tasks = s.Tasks.Select(t => t.ListId != id ? t : TaskItem.Restore(t.Id, t.Title, t.Notes, null, t.Priority, t.DueAt, t.ReminderAt, t.CreatedAt, t.IsCompleted, t.CompletedAt, t.Recurrence)).ToArray(),
        Document = s.Document with
        {
            Lists = s.Document.Lists.Where(l => l.Id != id).ToArray()
        }
    }, cancellationToken);

    public Task BackupAsync(string destination, CancellationToken cancellationToken = default) => ExclusiveAsync(() => repository.BackupAsync(destination, cancellationToken), false, cancellationToken);
    public Task RestoreAsync(string source, CancellationToken cancellationToken = default) => ExclusiveAsync(() => repository.RestoreAsync(source, cancellationToken), true, cancellationToken);
    public Task ExportConfigurationAsync(string destination, CancellationToken cancellationToken = default) => ExclusiveAsync(() => repository.ExportConfigurationAsync(destination, cancellationToken), false, cancellationToken);
    public Task ImportConfigurationAsync(string source, CancellationToken cancellationToken = default) => ExclusiveAsync(() => repository.ImportConfigurationAsync(source, cancellationToken), true, cancellationToken);
    private async Task ExclusiveAsync(Func<Task> action, bool reload, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(action, cancellationToken).ConfigureAwait(false);
            if (reload)
                State = await repository.LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
        if (reload)
        {
            ChangedDetailed?.Invoke(this, new(WorkbenchArea.All));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public Task RestorePrimaryWidgetsAsync(Guid profileId, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var profile = s.Document.Profiles.Single(p => p.Id == profileId);
        var widgets = profile.Widgets.ToList();
        foreach (var kind in new[] { WidgetKind.FileBrowser, WidgetKind.Todo, WidgetKind.Calendar, WidgetKind.Notes, WidgetKind.AppDock })
        {
            var index = widgets.FindIndex(w => w.Kind == kind && w.NoteId is null && w.ZoneId is null);
            if (index >= 0) widgets[index] = widgets[index] with { IsVisible = true };
            else
            {
                var (x, y, width, height) = kind switch
                {
                    WidgetKind.Todo => (40, 40, 360, 320),
                    WidgetKind.Calendar => (40, 380, 360, 430),
                    WidgetKind.Notes => (420, 40, 360, 380),
                    WidgetKind.AppDock => (420, 720, 700, 150),
                    _ => (800, 40, 760, 620)
                };
                widgets.Add(new(Guid.NewGuid(), kind, x, y, width, height));
            }
        }
        if (profile.Widgets.SequenceEqual(widgets)) return s;
        return s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { Widgets = widgets.ToArray() } : p).ToArray() } };
    }, cancellationToken);

    public Task SaveFileViewAsync(FileViewState view, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == s.Document.ActiveProfileId ? p with { FileView = view } : p).ToArray() } }, cancellationToken);
    public Task SaveFileViewAsync(Guid profileId, FileViewState view, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { FileView = view } : p).ToArray() } }, cancellationToken);
    public Task SaveTaskViewAsync(Guid profileId, TaskViewState view, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var profile = s.Document.Profiles.FirstOrDefault(p => p.Id == profileId);
        if (profile is null || profile.TaskView == view) return s;
        return s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { TaskView = view } : p).ToArray() } };
    }, cancellationToken);
    public Task SaveNoteViewAsync(Guid profileId, NoteViewState view, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var profile = s.Document.Profiles.FirstOrDefault(p => p.Id == profileId);
        if (profile is null || profile.NoteView == view) return s;
        return s with { Document = s.Document with { Profiles = s.Document.Profiles.Select(p => p.Id == profileId ? p with { NoteView = view } : p).ToArray() } };
    }, cancellationToken);
    public Task SetAutoClassificationAsync(bool enabled, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { AutoClassify = enabled } }, cancellationToken);
}
