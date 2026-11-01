using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class WorkbenchServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.Parse("2026-11-01T09:00:00Z");
    }
    private readonly Clock _clock = new();
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "data.db"));
        await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), _clock);
        await service.InitializeAsync();
        return service;
    }
    [Fact]
    public async Task Initialize_CreatesThreeProfilesWithoutFictitiousTasks()
    {
        var service = await Open();
        Assert.Equal(3, service.State.Document.Profiles.Length);
        Assert.Empty(service.State.Tasks);
    }
    [Fact]
    public async Task CompletingRepeatedTask_IsIdempotentAndRecordsHistory()
    {
        var service = await Open();
        var id = await service.SaveTaskAsync(new("每天", DueAt: _clock.UtcNow, Recurrence: RecurrenceRule.Create(RecurrenceFrequency.Daily), Tags: ["工作"], Subtasks: [new(Guid.NewGuid(), "步骤")]));
        await service.SetCompletedAsync([id]);
        await service.SetCompletedAsync([id]);
        Assert.Equal(2, service.State.Tasks.Length);
        Assert.Single(service.State.Document.History);
        var next = Assert.Single(service.State.Tasks, t => !t.IsCompleted);
        Assert.Equal(_clock.UtcNow.AddDays(1), next.DueAt);
        Assert.Equal("工作", service.State.Document.TaskDetails.Single(d => d.TaskId == next.Id).Tags[0]);
        var restored = await Open();
        Assert.Equal(2, restored.State.Tasks.Length);
    }
    [Fact]
    public async Task ModeSwitch_DoesNotForkDataOrLoseTaskDetails()
    {
        var service = await Open();
        var id = await service.SaveTaskAsync(new("跨模式", Tags: ["标签"]));
        for (var i = 0; i < 20; i++)
            await service.SetModeAsync(i % 2 == 0 ? WorkspaceMode.Floating : WorkspaceMode.Unified);
        Assert.Equal(id, Assert.Single(service.State.Tasks).Id);
        Assert.Equal("标签", Assert.Single(service.State.Document.TaskDetails).Tags[0]);
        Assert.Single((await Open()).State.Tasks);
    }
    [Fact]
    public async Task ReminderClaim_IsPersistedAndNotDuplicatedAfterRestart()
    {
        var service = await Open();
        await service.SaveTaskAsync(new("提醒", ReminderAt: _clock.UtcNow.AddMinutes(-1)));
        Assert.Single(await service.ClaimRemindersAsync());
        Assert.Empty(await service.ClaimRemindersAsync());
        Assert.Empty(await (await Open()).ClaimRemindersAsync());
    }
    [Fact]
    public async Task ConcurrentQuickAdds_AreNotLost()
    {
        var service = await Open();
        await Task.WhenAll(Enumerable.Range(1, 20).Select(i => service.SaveTaskAsync(new("任务" + i))));
        Assert.Equal(20, (await Open()).State.Tasks.Length);
    }
    [Fact]
    public async Task EditingProfile_PreservesNavigationOrder()
    {
        var service = await Open();
        var ids = service.State.Document.Profiles.Select(p => p.Id).ToArray();
        await service.SaveProfileAsync(service.State.ActiveProfile with
        {
            Theme = "light"
        });
        Assert.Equal(ids, service.State.Document.Profiles.Select(p => p.Id));
    }
    [Fact]
    public async Task WeeklyRecurrence_UsesOriginalLocalWeekdayAndMidnight()
    {
        var service = await Open();
        var due = DateTimeOffset.Parse("2026-11-02T00:15:00+08:00");
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Weekly, daysOfWeek: [DayOfWeek.Monday]);
        var id = await service.SaveTaskAsync(new("每周一", DueAt: due, Recurrence: rule));
        await service.SetCompletedAsync([id]);
        Assert.Equal(due.AddDays(7).ToUniversalTime(), Assert.Single(service.State.Tasks, t => !t.IsCompleted).DueAt);
    }
    [Fact]
    public async Task Settings_InvalidProfileDoesNotPartiallySavePreferences()
    {
        var service = await Open();
        var prior = service.State.Document;
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveSettingsAsync(service.State.ActiveProfile with { Name = "" }, true, false, false, true, "Ctrl+Alt+P"));
        var actual = (await Open()).State.Document;
        Assert.Equal(prior.StartupEnabled, actual.StartupEnabled);
        Assert.Equal(prior.RemindersEnabled, actual.RemindersEnabled);
        Assert.Equal(prior.Hotkey, actual.Hotkey);
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
