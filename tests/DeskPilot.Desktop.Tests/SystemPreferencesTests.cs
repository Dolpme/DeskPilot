using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class SystemPreferencesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotPreferences", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_directory, "test.db"));
        await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        return service;
    }

    [Fact]
    public async Task Restore_AppliesRestoredSystemPreferencesAndKeepsRestoredContent()
    {
        using var service = await Open();
        await service.SetPreferencesAsync(true, true, true, false, "Ctrl+Alt+R");
        await service.SaveTaskAsync(new("备份内任务"));
        var backup = Path.Combine(_directory, "backup.db");
        await service.BackupAsync(backup);
        await service.SetPreferencesAsync(false, false, true, false, "Ctrl+Alt+Space");
        (string Hotkey, bool Startup) applied = ("Ctrl+Alt+Space", false);
        var preferences = new SystemPreferencesCoordinator(service, (hotkey, startup) => applied = (hotkey, startup));

        await preferences.RestoreAsync(backup);

        Assert.Equal(("Ctrl+Alt+R", true), applied);
        Assert.Equal("Ctrl+Alt+R", service.State.Document.Hotkey);
        Assert.True(service.State.Document.StartupEnabled);
        Assert.Equal("备份内任务", Assert.Single(service.State.Tasks).Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_WhenSystemApplyFails_RetainsRestoredContentAndCompensatesPreferences(bool startupFailure)
    {
        using var service = await Open();
        await service.SetPreferencesAsync(true, false, false, true, "Ctrl+Alt+R");
        await service.SaveTaskAsync(new("仍须恢复的任务"));
        var backup = Path.Combine(_directory, "backup.db");
        await service.BackupAsync(backup);
        await service.SetPreferencesAsync(false, true, true, false, "Ctrl+Alt+Space");
        (string Hotkey, bool Startup) applied = ("Ctrl+Alt+Space", false);
        var preferences = new SystemPreferencesCoordinator(service, (hotkey, startup) =>
        {
            applied = (hotkey, startupFailure ? applied.Startup : startup);
            if (hotkey == "Ctrl+Alt+R") throw new InvalidOperationException(startupFailure ? "registry denied" : "hotkey occupied");
            applied = (hotkey, startup);
        });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => preferences.RestoreAsync(backup));

        Assert.Contains("数据已恢复", failure.Message);
        Assert.Equal(("Ctrl+Alt+Space", false), applied);
        using var reopened = await Open();
        Assert.Equal("Ctrl+Alt+Space", reopened.State.Document.Hotkey);
        Assert.False(reopened.State.Document.StartupEnabled);
        Assert.False(reopened.State.Document.RemindersEnabled);
        Assert.True(reopened.State.Document.ReducedMotion);
        Assert.Equal("仍须恢复的任务", Assert.Single(reopened.State.Tasks).Title);
    }

    [Fact]
    public async Task Save_WhenPersistenceFails_RestoresPreviouslyAppliedSystemPreferences()
    {
        using var service = await Open();
        (string Hotkey, bool Startup) applied = (service.State.Document.Hotkey, false);
        var preferences = new SystemPreferencesCoordinator(service, (hotkey, startup) => applied = (hotkey, startup));
        await Assert.ThrowsAsync<IOException>(() => preferences.SaveAsync("Ctrl+Alt+R", true, () => throw new IOException("database unavailable")));
        Assert.Equal((service.State.Document.Hotkey, false), applied);
    }

    [Fact]
    public async Task ConcurrentSaves_AFailedEarlierSaveCannotUndoTheLaterSuccessfulSystemSettings()
    {
        using var service = await Open();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        (string Hotkey, bool Startup) applied = (service.State.Document.Hotkey, false);
        var preferences = new SystemPreferencesCoordinator(service, (hotkey, startup) => applied = (hotkey, startup));
        var first = preferences.SaveAsync("Ctrl+Alt+R", true, async () =>
        {
            entered.SetResult();
            await release.Task;
            throw new IOException("first persistence failed");
        });
        await entered.Task;
        var second = preferences.SaveAsync("Ctrl+Alt+S", true,
            () => service.SetPreferencesAsync(true, true, true, false, "Ctrl+Alt+S"));
        release.SetResult();
        await Assert.ThrowsAsync<IOException>(() => first);
        await second;
        Assert.Equal((service.State.Document.Hotkey, service.State.Document.StartupEnabled), applied);
        Assert.Equal(("Ctrl+Alt+S", true), applied);
    }

    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
