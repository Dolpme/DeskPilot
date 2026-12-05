using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Files;

namespace DeskPilot.Application.Services;

public sealed record TaskDraft(string Title, string? Notes = null, Guid? ListId = null, TaskPriority Priority = TaskPriority.None,
    DateTimeOffset? DueAt = null, DateTimeOffset? ReminderAt = null, RecurrenceRule? Recurrence = null, string[]? Tags = null, Subtask[]? Subtasks = null);

public sealed partial class WorkbenchService(IWorkbenchRepository repository, IClock clock) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _reminderGate = new(1, 1);
    public WorkbenchState State { get; private set; } = WorkbenchState.Empty;
    public event EventHandler? Changed;
    public event EventHandler<WorkbenchChangedEventArgs>? ChangedDetailed;
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        State = await Task.Run(() => repository.LoadAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        State = GlobalFileMigration.Upgrade(State, clock.UtcNow);
        if (State.Document.Profiles.Length == 0)
        {
            var zones = State.Zones.ToList();
            var profiles = new List<WorkspaceProfile>();
            foreach (var name in new[] { "工作", "日常", "专注" })
            {
                var widgets = new List<WidgetState>
                {
                    new(Guid.NewGuid(), WidgetKind.Todo, 60, 60, 380, 360),
                    new(Guid.NewGuid(), WidgetKind.Calendar, 460, 60, 420, 360),
                    new(Guid.NewGuid(), WidgetKind.Notes, 920, 80, 340, 380),
                    new(Guid.NewGuid(), WidgetKind.AppDock, 400, 790, 640, 140)
                };
                widgets.Add(new WidgetState(Guid.NewGuid(), WidgetKind.FileBrowser, 460, 100, 760, 620));
                profiles.Add(new(Guid.NewGuid(), name, WorkspaceMode.Unified, "dark", 0.95,
                    widgets.Select(w => w with { Layer = WindowLayer.DesktopEmbedded, IsLocked = true }).ToArray(),
                    zones.Select(z => z.Id).ToArray(), FileView: new()));
            }
            var doc = State.Document with
            {
                Profiles = profiles.ToArray(),
                ActiveProfileId = profiles[0].Id
            };
            var initial = State with
            {
                Zones = zones.ToArray(),
                Document = doc
            };
            await repository.SaveAsync(initial, cancellationToken).ConfigureAwait(false);
            State = initial;
        }
        State.Validate();
    }

    private async Task UpdateAsync(Func<WorkbenchState, WorkbenchState> update, CancellationToken cancellationToken = default)
    {
        var changed = false;
        var areas = WorkbenchArea.None;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var next = update(State);
            if (ReferenceEquals(next, State))
                return;
            next.Validate();
            await Task.Run(() => repository.SaveAsync(next, cancellationToken), cancellationToken).ConfigureAwait(false);
            areas = WorkbenchChanges.Between(State, next);
            State = next;
            changed = true;
        }
        finally { _gate.Release(); }
        if (changed)
        {
            ChangedDetailed?.Invoke(this, new(areas));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<Guid> SaveTaskAsync(TaskDraft draft, Guid? id = null, CancellationToken cancellationToken = default)
    {
        var taskId = id ?? Guid.NewGuid();
        await UpdateAsync(s =>
        {
            var prior = s.Tasks.FirstOrDefault(t => t.Id == taskId);
            if (id.HasValue && prior is null)
                throw new KeyNotFoundException("Task no longer exists.");
            if (draft.Recurrence is not null && draft.DueAt is null)
                throw new ArgumentException("重复任务需要截止日期。");
            if (draft.ListId.HasValue && s.Document.Lists.All(l => l.Id != draft.ListId))
                throw new ArgumentException("清单不存在。");
            var task = TaskItem.Restore(taskId, draft.Title, draft.Notes, draft.ListId, draft.Priority, draft.DueAt?.ToUniversalTime(), draft.ReminderAt?.ToUniversalTime(), prior?.CreatedAt ?? clock.UtcNow,
                prior?.IsCompleted ?? false, prior?.CompletedAt, draft.Recurrence);
            var details = s.Document.TaskDetails.FirstOrDefault(d => d.TaskId == taskId) ?? new(taskId, [], []);
            details = details with
            {
                Tags = CleanTags(draft.Tags ?? []),
                Subtasks = draft.Subtasks ?? [],
                LastRemindedFor = prior?.ReminderAt == task.ReminderAt ? details.LastRemindedFor : null,
                RecurrenceAnchor = prior?.DueAt == task.DueAt && prior?.Recurrence == task.Recurrence ? details.RecurrenceAnchor : draft.DueAt
            };
            return s with
            {
                Tasks = Upsert(s.Tasks, task, t => t.Id),
                Document = s.Document with
                {
                    TaskDetails = Upsert(s.Document.TaskDetails, details, d => d.TaskId)
                }
            };
        }, cancellationToken).ConfigureAwait(false);
        return taskId;
    }

    public Task SetCompletedAsync(IEnumerable<Guid> ids, bool completed = true, CancellationToken cancellationToken = default)
    {
        var selected = ids.ToHashSet();
        return UpdateAsync(s =>
        {
            var tasks = s.Tasks.ToList();
            var details = s.Document.TaskDetails.ToList();
            var history = s.Document.History.ToList();
            foreach (var original in s.Tasks.Where(t => selected.Contains(t.Id) && t.IsCompleted != completed))
            {
                var index = tasks.FindIndex(t => t.Id == original.Id);
                tasks[index] = completed ? original.MarkCompleted(clock.UtcNow) : original.Reopen();
                history.Add(new(Guid.NewGuid(), original.Id, original.Title, clock.UtcNow, completed));
                var detail = details.FirstOrDefault(d => d.TaskId == original.Id) ?? new(original.Id, [], []);
                if (completed && original.Recurrence is not null && original.DueAt is DateTimeOffset due && detail.NextTaskId is null)
                {
                    var anchor = detail.RecurrenceAnchor ?? due;
                    var nextDue = RecurrenceSchedule.Next(original.Recurrence, anchor, clock.UtcNow > due ? clock.UtcNow : due);
                    var next = TaskItem.Create(original.Title, clock.UtcNow, original.Notes, original.ListId, original.Priority, nextDue,
                        original.ReminderAt is DateTimeOffset reminder ? nextDue - (due - reminder) : null, original.Recurrence);
                    tasks.Add(next);
                    details.Add(new(next.Id, detail.Tags, detail.Subtasks.Select(st => st with { Id = Guid.NewGuid(), IsCompleted = false }).ToArray(), detail.SeriesId ?? original.Id, RecurrenceAnchor: anchor));
                    detail = detail with
                    {
                        NextTaskId = next.Id,
                        SeriesId = detail.SeriesId ?? original.Id,
                        RecurrenceAnchor = anchor
                    };
                }
                // Reopening changes this occurrence only. A successor may already contain user
                // edits, and retaining NextTaskId prevents a second successor on recompletion.
                details.RemoveAll(d => d.TaskId == detail.TaskId);
                details.Add(detail);
            }
            if (history.Count == s.Document.History.Length)
                return s;
            return s with
            {
                Tasks = tasks.ToArray(),
                Document = s.Document with
                {
                    TaskDetails = details.ToArray(),
                    History = history.ToArray()
                }
            };
        }, cancellationToken);
    }

    public async Task DeliverRemindersAsync(Func<int, CancellationToken, Task> notify, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notify);
        await _reminderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var due = PendingReminders(State);
            if (due.Length == 0) return;
            // Request first, persist acknowledgement second. A crash between these steps
            // may repeat a request, but a failed request must not silently lose a reminder.
            await notify(due.Length, cancellationToken).ConfigureAwait(false);
            await UpdateAsync(s => AcknowledgeReminders(s, due), cancellationToken).ConfigureAwait(false);
        }
        finally { _reminderGate.Release(); }
    }

    public async Task<TaskItem[]> ClaimRemindersAsync(CancellationToken cancellationToken = default)
    {
        TaskItem[] claimed = [];
        await UpdateAsync(s =>
        {
            claimed = PendingReminders(s);
            return AcknowledgeReminders(s, claimed);
        }, cancellationToken).ConfigureAwait(false);
        return claimed;
    }

    private TaskItem[] PendingReminders(WorkbenchState state) => !state.Document.RemindersEnabled ? [] :
        state.Tasks.Where(t => !t.IsCompleted && t.ReminderAt.HasValue && t.ReminderAt <= clock.UtcNow &&
            state.Document.TaskDetails.FirstOrDefault(d => d.TaskId == t.Id)?.LastRemindedFor != t.ReminderAt).ToArray();

    private static WorkbenchState AcknowledgeReminders(WorkbenchState state, TaskItem[] sent)
    {
        var details = state.Document.TaskDetails;
        foreach (var reminder in sent)
        {
            var current = state.Tasks.FirstOrDefault(t => t.Id == reminder.Id);
            if (current is null || current.IsCompleted || current.ReminderAt != reminder.ReminderAt) continue;
            var detail = details.FirstOrDefault(d => d.TaskId == current.Id) ?? new(current.Id, [], []);
            if (detail.LastRemindedFor == reminder.ReminderAt) continue;
            details = Upsert(details, detail with { LastRemindedFor = reminder.ReminderAt }, d => d.TaskId);
        }
        return ReferenceEquals(details, state.Document.TaskDetails) ? state : state with { Document = state.Document with { TaskDetails = details } };
    }

    public Task SetModeAsync(WorkspaceMode mode, CancellationToken cancellationToken = default) => UpdateAsync(s =>
        s with
        {
            Document = s.Document with
            {
                Profiles = s.Document.Profiles.Select(p => p.Id == s.Document.ActiveProfileId ? p with { Mode = mode } : p).ToArray()
            }
        }, cancellationToken);

    private static T[] Upsert<T, TKey>(T[] items, T value, Func<T, TKey> key)
    {
        var index = Array.FindIndex(items, i => EqualityComparer<TKey>.Default.Equals(key(i), key(value)));
        if (index < 0)
            return [.. items, value];
        var result = (T[])items.Clone();
        result[index] = value;
        return result;
    }
    private static string[] CleanTags(IEnumerable<string> tags) => tags.Select(t => t.Trim().TrimStart('#')).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public void Dispose() { _gate.Dispose(); _reminderGate.Dispose(); }
}
