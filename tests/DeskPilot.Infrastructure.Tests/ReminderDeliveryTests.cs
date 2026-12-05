using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class ReminderDeliveryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotReminderDelivery", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_directory, "test.db"));
        await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        return service;
    }

    [Fact]
    public async Task FailedNotification_RemainsPendingAfterRestartAndSuccessfulRequestIsDeduplicated()
    {
        using var service = await Open();
        await service.SaveTaskAsync(new("失败后仍须提醒", ReminderAt: DateTimeOffset.UtcNow.AddMinutes(-1)));
        await Assert.ThrowsAsync<IOException>(() => service.DeliverRemindersAsync((_, _) => throw new IOException("notification failed")));
        using var reopened = await Open();
        var requests = 0;
        await reopened.DeliverRemindersAsync((count, _) => { requests += count; return Task.CompletedTask; });
        Assert.Equal(1, requests);
        using var again = await Open();
        await again.DeliverRemindersAsync((count, _) => { requests += count; return Task.CompletedTask; });
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task ChangingReminderWhileNotificationIsPending_DoesNotAcknowledgeTheNewReminder()
    {
        using var service = await Open();
        var task = await service.SaveTaskAsync(new("并发延后", ReminderAt: DateTimeOffset.UtcNow.AddMinutes(-1)));
        var next = DateTimeOffset.UtcNow.AddSeconds(-10);
        await service.DeliverRemindersAsync(async (_, _) => await service.SnoozeAsync(task, next));
        var requests = 0;
        await service.DeliverRemindersAsync((count, _) => { requests += count; return Task.CompletedTask; });
        Assert.Equal(1, requests);
        Assert.Equal(next, service.State.Document.TaskDetails.Single(d => d.TaskId == task).LastRemindedFor);
    }

    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
