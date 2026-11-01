using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Tasks;

namespace DeskPilot.Application.Services;

public sealed class TaskService(ITaskRepository repository, IClock clock)
{
    public async Task<TaskItem> CreateAsync(
        string title,
        string? notes = null,
        Guid? listId = null,
        TaskPriority priority = TaskPriority.None,
        DateTimeOffset? dueAt = null,
        DateTimeOffset? reminderAt = null,
        RecurrenceRule? recurrence = null,
        CancellationToken cancellationToken = default)
    {
        var task = TaskItem.Create(title, clock.UtcNow, notes, listId, priority, dueAt, reminderAt, recurrence);
        await repository.SaveAsync(task, cancellationToken).ConfigureAwait(false);
        return task;
    }

    public async Task<TaskItem?> CompleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var task = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        var completed = task.MarkCompleted(clock.UtcNow);
        await repository.SaveAsync(completed, cancellationToken).ConfigureAwait(false);
        return completed;
    }

    public async Task<TaskItem?> ReopenAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var task = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return null;
        }

        var reopened = task.Reopen();
        await repository.SaveAsync(reopened, cancellationToken).ConfigureAwait(false);
        return reopened;
    }

    public Task<IReadOnlyList<TaskItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        repository.GetAllAsync(cancellationToken);
}
