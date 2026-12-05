using DeskPilot.Application.Services;

namespace DeskPilot.Desktop;

/// <summary>Coordinates native preference application with local persistence.</summary>
public sealed class SystemPreferencesCoordinator(WorkbenchService service, Action<string, bool> apply)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public Task RestoreAsync(string source, CancellationToken cancellationToken = default) =>
        ExclusiveAsync(() => RestoreCoreAsync(source, cancellationToken), cancellationToken);
    public Task SaveAsync(string hotkey, bool startup, Func<Task> persist) =>
        ExclusiveAsync(() => SaveCoreAsync(hotkey, startup, persist));

    private async Task ExclusiveAsync(Func<Task> action, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try { await action(); }
        finally { _gate.Release(); }
    }
    private async Task RestoreCoreAsync(string source, CancellationToken cancellationToken)
    {
        var previous = service.State.Document;
        await service.RestoreAsync(source, cancellationToken);
        var restored = service.State.Document;
        try
        {
            apply(restored.Hotkey, restored.StartupEnabled);
        }
        catch (Exception failure)
        {
            var failures = new List<Exception> { failure };
            try { apply(previous.Hotkey, previous.StartupEnabled); }
            catch (Exception rollback) { failures.Add(rollback); }
            // Preserve restored content and its other preferences. Compensation must not be
            // cancelled after the database has already been replaced.
            try
            {
                await service.SetPreferencesAsync(previous.StartupEnabled, restored.RemindersEnabled,
                    restored.ShowClock, restored.ReducedMotion, previous.Hotkey);
            }
            catch (Exception rollback) { failures.Add(rollback); }
            throw new InvalidOperationException(failures.Count == 1
                ? "数据已恢复，但 Windows 系统设置应用失败；快捷键和开机启动已恢复为恢复前设置。请在设置中重新选择。"
                : "数据已恢复，但 Windows 系统设置应用与补偿未全部成功；请检查快捷键、开机启动和数据目录权限。",
                failures.Count == 1 ? failure : new AggregateException(failures));
        }
    }
    private async Task SaveCoreAsync(string hotkey, bool startup, Func<Task> persist)
    {
        var previous = service.State.Document;
        try
        {
            apply(hotkey, startup);
            await persist();
        }
        catch (Exception failure)
        {
            try { apply(previous.Hotkey, previous.StartupEnabled); }
            catch (Exception rollback)
            {
                throw new InvalidOperationException("设置保存失败，Windows 系统设置补偿也未成功。请检查快捷键和开机启动。", new AggregateException(failure, rollback));
            }
            throw;
        }
    }
}
