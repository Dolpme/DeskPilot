using DeskPilot.Core.Tasks;

namespace DeskPilot.Core.Tests;

public sealed class TaskItemTests
{
    [Fact]
    public void MarkCompleted_RecordsCompletionAndReopenClearsIt()
    {
        var createdAt = DateTimeOffset.UtcNow.AddHours(-1);
        var completedAt = DateTimeOffset.UtcNow;
        var task = TaskItem.Create("Prepare report", createdAt);

        var completed = task.MarkCompleted(completedAt);
        var reopened = completed.Reopen();

        Assert.True(completed.IsCompleted);
        Assert.Equal(completedAt, completed.CompletedAt);
        Assert.False(reopened.IsCompleted);
        Assert.Null(reopened.CompletedAt);
        Assert.Equal(task.Id, reopened.Id);
    }

    [Fact]
    public void Create_TrimsTitleAndRejectsBlankTitle()
    {
        var task = TaskItem.Create("  Review drawing  ", DateTimeOffset.UtcNow);
        Assert.Equal("Review drawing", task.Title);
        Assert.Throws<ArgumentException>(() => TaskItem.Create("  ", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Restore_RejectsInconsistentCompletionState()
    {
        Assert.Throws<ArgumentException>(() => TaskItem.Restore(
            Guid.NewGuid(), "Task", null, null, TaskPriority.None, null, null,
            DateTimeOffset.UtcNow, true, null, null));
    }
}
