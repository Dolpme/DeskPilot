using DeskPilot.Application.Services;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Infrastructure.Tests;

public sealed class TaskQueriesTests
{
    [Fact]
    public void SmartViews_RespectLocalDateAndCompletion()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var due = new DateTimeOffset(today.ToDateTime(new TimeOnly(12, 0)), TimeZoneInfo.Local.GetUtcOffset(today.ToDateTime(new TimeOnly(12, 0))));
        var a = TaskItem.Create("今日", due, dueAt: due);
        var b = TaskItem.Create("未来", due, dueAt: due.AddDays(1));
        var c = TaskItem.Create("完成", due).MarkCompleted(due);
        var state = WorkbenchState.Empty with
        {
            Tasks = [a, b, c],
            Document = new()
            {
                TaskDetails = [new(a.Id, ["工作"], [])]
            }
        };
        Assert.Equal(a.Id, Assert.Single(TaskQueries.Filter(state, TaskView.Today, today)).Id);
        Assert.Equal(b.Id, Assert.Single(TaskQueries.Filter(state, TaskView.Upcoming, today)).Id);
        Assert.Equal(c.Id, Assert.Single(TaskQueries.Filter(state, TaskView.Completed, today)).Id);
        Assert.Equal(a.Id, Assert.Single(TaskQueries.Filter(state, TaskView.All, today, "工作")).Id);
    }
}
