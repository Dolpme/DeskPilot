namespace DeskPilot.Core.Tasks;

public sealed class TaskItem
{
    public Guid Id
    {
        get;
    }
    public string Title
    {
        get;
    }
    public string? Notes
    {
        get;
    }
    public Guid? ListId
    {
        get;
    }
    public TaskPriority Priority
    {
        get;
    }
    public DateTimeOffset? DueAt
    {
        get;
    }
    public DateTimeOffset? ReminderAt
    {
        get;
    }
    public DateTimeOffset CreatedAt
    {
        get;
    }
    public bool IsCompleted
    {
        get;
    }
    public DateTimeOffset? CompletedAt
    {
        get;
    }
    public RecurrenceRule? Recurrence
    {
        get;
    }

    private TaskItem(
        Guid id,
        string title,
        string? notes,
        Guid? listId,
        TaskPriority priority,
        DateTimeOffset? dueAt,
        DateTimeOffset? reminderAt,
        DateTimeOffset createdAt,
        bool isCompleted,
        DateTimeOffset? completedAt,
        RecurrenceRule? recurrence)
    {
        Id = id;
        Title = title;
        Notes = notes;
        ListId = listId;
        Priority = priority;
        DueAt = dueAt;
        ReminderAt = reminderAt;
        CreatedAt = createdAt;
        IsCompleted = isCompleted;
        CompletedAt = completedAt;
        Recurrence = recurrence;
    }

    public static TaskItem Create(
        string title,
        DateTimeOffset createdAt,
        string? notes = null,
        Guid? listId = null,
        TaskPriority priority = TaskPriority.None,
        DateTimeOffset? dueAt = null,
        DateTimeOffset? reminderAt = null,
        RecurrenceRule? recurrence = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (id == Guid.Empty)
            throw new ArgumentException("Task id cannot be empty.", nameof(id));
        if (listId == Guid.Empty)
            throw new ArgumentException("List id cannot be empty.", nameof(listId));
        if (!Enum.IsDefined(priority))
            throw new ArgumentOutOfRangeException(nameof(priority));
        return new TaskItem(
            id ?? Guid.NewGuid(), title.Trim(), NormalizeOptionalText(notes), listId, priority,
            dueAt, reminderAt, createdAt, false, null, recurrence);
    }

    /// <summary>Rehydrates a validated task from local persistence.</summary>
    public static TaskItem Restore(
        Guid id,
        string title,
        string? notes,
        Guid? listId,
        TaskPriority priority,
        DateTimeOffset? dueAt,
        DateTimeOffset? reminderAt,
        DateTimeOffset createdAt,
        bool isCompleted,
        DateTimeOffset? completedAt,
        RecurrenceRule? recurrence)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Task id cannot be empty.", nameof(id));
        }

        if (listId == Guid.Empty)
        {
            throw new ArgumentException("List id cannot be empty.", nameof(listId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (isCompleted != completedAt.HasValue)
        {
            throw new ArgumentException("CompletedAt must be present exactly when the task is completed.", nameof(completedAt));
        }

        if (!Enum.IsDefined(priority))
        {
            throw new ArgumentOutOfRangeException(nameof(priority));
        }

        return new TaskItem(
            id, title.Trim(), NormalizeOptionalText(notes), listId, priority,
            dueAt, reminderAt, createdAt, isCompleted, completedAt, recurrence);
    }

    public TaskItem MarkCompleted(DateTimeOffset completedAt) => IsCompleted
        ? this
        : new TaskItem(Id, Title, Notes, ListId, Priority, DueAt, ReminderAt, CreatedAt, true, completedAt, Recurrence);

    public TaskItem Reopen() => !IsCompleted
        ? this
        : new TaskItem(Id, Title, Notes, ListId, Priority, DueAt, ReminderAt, CreatedAt, false, null, Recurrence);

    public TaskItem Rename(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return new TaskItem(Id, title.Trim(), Notes, ListId, Priority, DueAt, ReminderAt, CreatedAt, IsCompleted, CompletedAt, Recurrence);
    }

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
