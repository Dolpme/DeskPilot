using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Avalonia.VisualTree;
using DeskPilot.Desktop.Widgets;

namespace DeskPilot.Desktop;

/// <summary>Composition root and process lifetime; business operations remain in Application.</summary>
internal sealed class DesktopRuntime(IClassicDesktopStyleApplicationLifetime lifetime, string directory, SingleInstanceGate instance)
{
    private readonly DispatcherTimer _pulse = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private WorkbenchService? _service;
    private UiContext? _context;
    private WorkspacePresenter? _presenter;
    private WindowsHost? _host;
    private bool _ticking, _quitting;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;
    private DateTimeOffset _lastReminder = DateTimeOffset.MinValue;
    private string DatabasePath => Path.Combine(directory, "deskpilot.db");
    public async Task StartAsync(bool background)
    {
        try
        {
            var db = new SqliteDatabase(DatabasePath);
            await Task.Run(() => db.InitializeAsync());
            _service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
            await _service.InitializeAsync();
            _context = new UiContext(_service, new WindowsFileCatalog()) { DataDirectory = directory, Quit = () => _ = QuitAsync() };
            _presenter = new WorkspacePresenter(_context);
            void Show() => Dispatcher.UIThread.Post(() => _presenter?.ShowWorkspace());
            _host = new WindowsHost(Show, () => Dispatcher.UIThread.Post(() => _ = _context.Run(() => _presenter.SwitchModeAsync(_service.State.ActiveProfile.Mode == WorkspaceMode.Unified ? WorkspaceMode.Floating : WorkspaceMode.Unified))),
                () => Dispatcher.UIThread.Post(() => _ = QuitAsync()), () => Dispatcher.UIThread.Post(() => _presenter?.RecoverDisplays()));
            _context.Platform = _host;
            if (!_host.RegisterHotkey(_service.State.Document.Hotkey))
                Log(_host.HotkeyError!);
            _host.ExplorerRecovered += (_, _) => Log("Explorer taskbar recreated; tray and component placement restored.");
            lifetime.ShutdownRequested += (_, e) => { if (!_quitting) { e.Cancel = true; _ = QuitAsync(); } };
            lifetime.Exit += (_, _) => Dispose();
            if (!background)
                _presenter.ShowWorkspace();
            await _context.Files.RefreshAsync();
            _pulse.Tick += Pulse;
            _pulse.Start();
            Log("Startup complete. Background=" + background);
        }
        catch (Exception ex) { Log(ex.ToString()); ShowRecovery(ex); }
    }
    private async void Pulse(object? sender, EventArgs e)
    {
        if (_ticking || _quitting || _context is null || _service is null)
            return;
        _ticking = true;
        try
        {
            if (instance.HasShutdownRequest())
            {
                _ = QuitAsync();
                return;
            }
            if (instance.HasActivationRequest())
                _presenter?.ShowWorkspace();
            _presenter?.MaintainDesktopLayer();
            var now = DateTimeOffset.UtcNow;
            if (now - _lastReminder > TimeSpan.FromSeconds(5))
            {
                _lastReminder = now;
                var due = await _service.ClaimRemindersAsync();
                if (due.Length > 0)
                {
                    _host?.NotifyReminder(due.Length);
                    Log($"Reminder notification requested for {due.Length} due item(s).");
                }
            }
            if (now - _lastRefresh > TimeSpan.FromSeconds(30))
            {
                _lastRefresh = now;
                await _context.Files.RefreshAsync();
                var windows = _presenter?.Windows ?? [];
                Log($"Health: windows={windows.Count}, file renders={windows.SelectMany(w => w.GetVisualDescendants()).OfType<FileWidget>().Sum(w => w.RenderCount)}.");
            }
        }
        catch (Exception ex) { Log(ex.ToString()); _context.Report("后台操作未完成：" + ex.Message); }
        finally { _ticking = false; }
    }
    private void ShowRecovery(Exception failure)
    {
        Dispose();
        var window = new Window { Title = "DeskPilot · 启动与数据恢复", Width = 660, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var error = Ui.Text(failure.Message, "muted");
        var recovering = false;
        var restore = Ui.Button("从完整备份恢复", async () =>
        {
            try
            {
                var files = await window.StorageProvider.OpenFilePickerAsync(new()
                {
                    Title = "选择 DeskPilot 数据库备份",
                    AllowMultiple = false
                });
                var path = files.FirstOrDefault()?.TryGetLocalPath();
                if (path is null)
                    return;
                await new SqliteWorkbenchRepository(new SqliteDatabase(DatabasePath)).RestoreAsync(path);
                recovering = true;
                window.Close();
                await StartAsync(false);
            }
            catch (Exception ex) { Log(ex.ToString()); error.Text = "恢复未完成：" + ex.Message; }
        }, "primary");
        window.Content = new StackPanel
        {
            Margin = new Thickness(26),
            Spacing = 18,
            Children =
        { Ui.Text("DeskPilot 无法打开本地数据", "heading"), Ui.Text("数据未被重置。可以选择有效备份恢复，或退出后保留数据目录进行检查。"), error, Ui.Text(directory, "muted"), restore, Ui.Action("退出", () => lifetime.Shutdown(1), "ghost") }
        };
        window.Closed += (_, _) => { if (!recovering && _service is null) lifetime.Shutdown(1); };
        window.Show();
    }
    private async Task QuitAsync()
    {
        if (_quitting)
            return;
        _quitting = true;
        _pulse.Stop();
        while (_ticking)
            await Task.Delay(25);
        try
        {
            if (_presenter is not null)
                await _presenter.FlushAsync();
        }
        catch (Exception ex) { Log(ex.ToString()); _context?.Report("保存未完成，应用保持运行：" + ex.Message); _quitting = false; _pulse.Start(); return; }
        Log("Clean shutdown; pending content saved.");
        Dispose();
        lifetime.Shutdown();
    }
    private void Dispose()
    {
        _pulse.Stop();
        _pulse.Tick -= Pulse;
        _presenter?.Dispose();
        _presenter = null;
        _host?.Dispose();
        _host = null;
        _context = null;
        _service?.Dispose();
        _service = null;
    }
    private void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(directory, "runtime.log"), DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
