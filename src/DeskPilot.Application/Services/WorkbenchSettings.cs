using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Tasks;

namespace DeskPilot.Application.Services;

public sealed partial class WorkbenchService
{
    public Task SaveSettingsAsync(WorkspaceProfile profile, bool startup, bool reminders, bool clockVisible, bool reducedMotion, string hotkey, CancellationToken cancellationToken = default)
        => UpdateAsync(s => s with { Document = s.Document with { Profiles = Upsert(s.Document.Profiles, profile, p => p.Id), StartupEnabled = startup, RemindersEnabled = reminders, ShowClock = clockVisible, ReducedMotion = reducedMotion, Hotkey = hotkey } }, cancellationToken);
    public Task SelectProfileAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { ActiveProfileId = id } }, cancellationToken);
    public Task SaveProfileAsync(WorkspaceProfile profile, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Profiles = Upsert(s.Document.Profiles, profile, p => p.Id) } }, cancellationToken);
    public Task SaveWidgetAsync(Guid profileId, WidgetState widget, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Document = s.Document with
        {
            Profiles = s.Document.Profiles.Select(p => p.Id != profileId ? p : p with { Widgets = Upsert(p.Widgets, widget, w => w.Id) }).ToArray()
        }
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
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
