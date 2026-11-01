using Avalonia.Controls;
using DeskPilot.Core.Workspaces;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Threading;

namespace DeskPilot.Desktop;

public sealed class WorkspacePresenter : IDisposable
{
    private readonly UiContext _context;
    private readonly Dictionary<Guid, (WidgetWindow Window, WidgetState State)> _floating = [];
    private MainWindow? _unified;
    private Window? _controller;
    private Action? _refreshController;
    private Guid _profileId;
    private WorkspaceMode? _mode;
    private bool _shown;
    private bool _disposed;
    private readonly SemaphoreSlim _reconcileGate = new(1, 1);
    public IReadOnlyList<Window> Windows => (_unified is null ? Enumerable.Empty<Window>() : new[] { _unified }).Concat(_floating.Values.Select(v => (Window)v.Window)).Concat(_controller is null ? [] : new[] { _controller }).ToArray();
    public WorkspacePresenter(UiContext context)
    {
        _context = context;
        context.Service.Changed += Changed;
        context.CurrentOwner = () => Windows.FirstOrDefault(w => w.IsActive) ?? Windows.FirstOrDefault(w => w.IsVisible);
        context.ShowWorkspace = ShowWorkspace;
        context.SwitchMode = SwitchModeAsync;
        context.OpenSettings = () => SettingsDialog.Open(context, this);
        context.ReportStatus = message => { _unified?.SetStatus(message); foreach (var f in _floating.Values) f.Window.SetStatus(message); };
    }
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() => { if (!_disposed) _ = _context.Run(ReconcileAsync); });
    public void ShowWorkspace()
    {
        if (_disposed)
            return;
        _shown = true;
        _ = _context.Run(async () => { await ReconcileAsync(); ActivateWorkspace(); });
    }
    private void ActivateWorkspace()
    {
        if (_unified is not null)
        {
            _unified.Show();
            if (_unified.WindowState == WindowState.Minimized)
                _unified.WindowState = WindowState.Normal;
            _unified.Activate();
        }
        else
            OpenController();
    }
    private async Task ReconcileAsync()
    {
        await _reconcileGate.WaitAsync();
        try
        {
            if (_disposed)
                return;
            // Save content before reconciliation can hide or destroy an editor. Geometry is flushed
            // by explicit transitions; writing it here would overwrite newly requested placements.
            if (_shown)
            {
                if (_unified is not null)
                    await _unified.FlushContentAsync();
                foreach (var entry in _floating.Values.ToArray())
                    await entry.Window.FlushContentAsync();
            }
            if (_disposed)
                return;
            var state = _context.Service.State;
            if (state.Document.Profiles.Length == 0)
                return;
            var profile = state.ActiveProfile;
            if (Avalonia.Application.Current is { } app)
                app.RequestedThemeVariant = profile.Theme switch
                {
                    "light" => ThemeVariant.Light,
                    "system" => ThemeVariant.Default,
                    _ => ThemeVariant.Dark
                };
            if (!_shown)
                return;
            if (_profileId != profile.Id || _mode != profile.Mode)
            {
                _unified?.CloseForTransition();
                _unified = null;
                foreach (var item in _floating.Values)
                    item.Window.CloseForTransition();
                _floating.Clear();
                _controller?.Close();
                _controller = null;
                _profileId = profile.Id;
                _mode = profile.Mode;
            }
            if (profile.Mode == WorkspaceMode.Unified)
            {
                if (_unified is null)
                {
                    _unified = new MainWindow(_context, this);
                    _unified.Show();
                }
                _unified.UpdateProfile();
                return;
            }
            var visible = profile.Widgets.Where(w => w.IsVisible && Enum.IsDefined(w.Kind) && w.Kind <= WidgetKind.AppDock
                && (w.ZoneId is null || state.Zones.Any(z => z.Id == w.ZoneId && z.IsVisible))
                && (w.NoteId is null || state.Document.Notes.Any(n => n.Id == w.NoteId && !n.IsHidden))).ToArray();
            var ids = visible.Select(w => w.Id).ToHashSet();
            foreach (var id in _floating.Keys.Where(id => !ids.Contains(id)).ToArray())
            {
                _floating[id].Window.CloseForTransition();
                _floating.Remove(id);
            }
            foreach (var widget in visible)
            {
                if (!_floating.TryGetValue(widget.Id, out var existing))
                {
                    var window = new WidgetWindow(_context, profile.Id, widget);
                    _floating[widget.Id] = (window, widget);
                    window.Show();
                }
                else if (existing.State != widget)
                {
                    existing.Window.Apply(widget);
                    _floating[widget.Id] = (existing.Window, widget);
                }
            }
            _refreshController?.Invoke();
        }
        finally { _reconcileGate.Release(); }
    }
    public async Task SwitchModeAsync(WorkspaceMode mode)
    {
        await FlushAsync();
        await _context.Service.SetModeAsync(mode);
        _shown = true;
        await ReconcileAsync();
        if (mode == WorkspaceMode.Floating)
            OpenController();
    }
    public async Task SelectProfileAsync(Guid id)
    {
        await FlushAsync();
        await _context.Service.SelectProfileAsync(id);
        _shown = true;
        await ReconcileAsync();
        await _context.Files.RefreshAsync();
    }
    public async Task FlushAsync()
    {
        if (_unified is not null)
            await _unified.FlushAsync();
        foreach (var entry in _floating.Values.ToArray())
            await entry.Window.FlushAsync();
    }
    public void RecoverDisplays()
    {
        if (!_shown)
            return;
        _unified?.EnsureVisible();
        foreach (var entry in _floating.Values.ToArray())
            entry.Window.EnsureVisible();
        MaintainDesktopLayer();
    }
    public void MaintainDesktopLayer()
    {
        foreach (var entry in _floating.Values.Where(v => v.State.Layer == WindowLayer.Desktop))
            entry.Window.ApplyLayer();
    }
    private void OpenController()
    {
        if (_controller is not null)
        {
            _controller.Show();
            _controller.Activate();
            return;
        }
        var window = new Window { Title = "DeskPilot · 自由桌面控制", Width = 440, Height = 580, MinWidth = 380, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        _controller = window;
        var panel = new StackPanel { Spacing = 14, Margin = new Thickness(22) };
        void Render()
        {
            panel.Children.Clear();
            panel.Children.Add(Ui.Text("自由桌面", "heading"));
            panel.Children.Add(Ui.Text("各组件独立移动。锁定、透明度和窗口层级可在组件 ⋯ 菜单中设置。", "muted"));
            var profiles = _context.Service.State.Document.Profiles;
            var select = new ComboBox { ItemsSource = profiles.Select(p => p.Name).ToArray(), SelectedIndex = Array.FindIndex(profiles, p => p.Id == _context.Service.State.Document.ActiveProfileId) };
            select.SelectionChanged += async (_, _) => { if (select.SelectedIndex >= 0 && profiles[select.SelectedIndex].Id != _context.Service.State.Document.ActiveProfileId) await _context.Run(() => SelectProfileAsync(profiles[select.SelectedIndex].Id)); };
            panel.Children.Add(select);
            panel.Children.Add(Ui.Button("返回整合工作台", () => _context.Run(() => SwitchModeAsync(WorkspaceMode.Unified)), "primary"));
            foreach (var widget in _context.Service.State.ActiveProfile.Widgets)
            {
                var controllerProfileId = _context.Service.State.Document.ActiveProfileId;
                var check = new CheckBox { Content = WidgetFactory.Title(_context, widget), IsChecked = widget.IsVisible };
                check.IsCheckedChanged += async (_, _) => await _context.Run(async () =>
                {
                    var latest = _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == controllerProfileId)?.Widgets.FirstOrDefault(w => w.Id == widget.Id);
                    if (latest is not null)
                        await _context.Service.SaveWidgetAsync(controllerProfileId, latest with
                        {
                            IsVisible = check.IsChecked == true
                        });
                });
                panel.Children.Add(check);
            }
            panel.Children.Add(Ui.Button("设置 / 备份 / 恢复", () => _context.Run(() => SettingsDialog.Open(_context, this))));
            panel.Children.Add(Ui.Button("将组件恢复到可见屏幕", () => { RecoverDisplays(); return Task.CompletedTask; }, "ghost"));
            panel.Children.Add(Ui.Action("退出 DeskPilot", () => _context.Quit?.Invoke(), "ghost"));
        }
        _refreshController = Render;
        Render();
        window.Content = Ui.Scroll(panel);
        window.Closed += (_, _) => { if (ReferenceEquals(_controller, window)) { _controller = null; _refreshController = null; } };
        window.Show();
    }
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _context.Service.Changed -= Changed;
        _unified?.CloseForTransition();
        foreach (var entry in _floating.Values)
            entry.Window.CloseForTransition();
        _floating.Clear();
        _controller?.Close();
        _controller = null;
        _unified = null;
    }
}
