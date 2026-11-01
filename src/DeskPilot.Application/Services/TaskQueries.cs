using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Services;

public enum TaskView
{
    Inbox, Today, Upcoming, Completed, Overdue, All, List
}
public static class TaskQueries
{
    public static TaskItem[] Filter(WorkbenchState state, TaskView view, DateOnly day, string search = "", Guid? listId = null, string? tag = null)
    {
        var details = state.Document.TaskDetails.ToDictionary(d => d.TaskId);
        return state.Tasks.Where(task =>
        {
            DateOnly? due = task.DueAt is DateTimeOffset date ? DateOnly.FromDateTime(date.LocalDateTime) : null;
            var matches = view switch
            {
                TaskView.Completed => task.IsCompleted,
                TaskView.Today => !task.IsCompleted && due == day,
                TaskView.Upcoming => !task.IsCompleted && due > day,
                TaskView.Overdue => !task.IsCompleted && due < day,
                TaskView.Inbox => !task.IsCompleted && task.ListId is null,
                TaskView.List => !task.IsCompleted && task.ListId == listId,
                _ => !task.IsCompleted
            };
            if (!matches)
                return false;
            details.TryGetValue(task.Id, out var detail);
            if (tag is not null && detail?.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase) != true)
                return false;
            return string.IsNullOrWhiteSpace(search) || new[] { task.Title, task.Notes ?? "", string.Join(' ', detail?.Tags ?? []), string.Join(' ', detail?.Subtasks.Select(s => s.Title) ?? []) }
                .Any(text => text.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
        }).OrderBy(t => t.IsCompleted).ThenByDescending(t => t.Priority).ThenBy(t => t.DueAt ?? DateTimeOffset.MaxValue).ThenBy(t => t.CreatedAt).ToArray();
    }
}
