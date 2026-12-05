using Avalonia.Controls;
using Avalonia.Threading;
using DeskPilot.Application.Services;
using DeskPilot.Application.Abstractions;
using DeskPilot.Windows;

namespace DeskPilot.Desktop;

public sealed class UiContext(WorkbenchService service, IFileCatalog catalog)
{
    public WorkbenchService Service { get; } = service;
    public IFileCatalog Catalog { get; } = catalog;
    public FileWorkspaceService Files { get; } = new(service, catalog);
    public WindowsShellIcons Icons { get; } = new();
    public Action<string>? Trace { get; init; }
    public Action<string>? ReportStatus
    {
        get; set;
    }
    public Func<Window?>? CurrentOwner
    {
        get; set;
    }
    public Func<Task>? OpenSettings
    {
        get; set;
    }
    public Func<Task>? ManageDesktop { get; set; }
    public Action? ShowWorkspace
    {
        get; set;
    }
    public Action? Quit
    {
        get; set;
    }
    public Func<DeskPilot.Core.Workspaces.WorkspaceMode, Task>? SwitchMode
    {
        get; set;
    }
    public WindowsHost? Platform
    {
        get; set;
    }
    public string DataDirectory { get; set; } = "";
    public bool IsolatedRun { get; init; }
    public SystemPreferencesCoordinator? SystemPreferences { get; set; }
    public Task RestoreAsync(string source, CancellationToken cancellationToken = default) =>
        SystemPreferences?.RestoreAsync(source, cancellationToken) ?? Service.RestoreAsync(source, cancellationToken);
    public async Task Run(Func<Task> action, string? success = null)
    {
        try
        {
            await action();
            if (success is not null)
                Report(success);
        }
        catch (Exception ex) { Trace?.Invoke("UI operation failed: " + ex); Report("操作未完成：" + ex.Message); }
    }
    public void Report(string message) => Dispatcher.UIThread.Post(() => ReportStatus?.Invoke(message));
    public async Task ShowDialog(Window dialog, Window? owner = null)
    {
        owner ??= CurrentOwner?.Invoke();
        if (owner is { IsVisible: true })
            await dialog.ShowDialog(owner);
        else
        {
            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            await closed.Task;
        }
    }
}
