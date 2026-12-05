using DeskPilot.Application.Services;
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
    private bool _emptyDesktopAnnounced;
    private readonly SemaphoreSlim _reconcileGate = new(1, 1);
    public IReadOnlyList<Window> Windows => (_unified is null ? Enumerable.Empty<Window>() : new[] { _unified }).Concat(_floating.Values.Select(v => (Window)v.Window)).Concat(_controller is null ? [] : new[] { _controller }).ToArray();
    public WorkspacePresenter(UiContext context)
    {
        _context = context;
        context.Service.ChangedDetailed += Changed;
        context.CurrentOwner = () => Windows.FirstOrDefault(w => w.IsActive) ?? Windows.FirstOrDefault(w => w.IsVisible);
        context.ShowWorkspace = ShowWorkspace;
        context.ManageDesktop = OpenDesktopManagerAsync;
        context.SwitchMode = SwitchModeAsync;
        context.OpenSettings = () => SettingsDialog.Open(context, this);
        context.ReportStatus = message => { _unified?.SetStatus(message); foreach (var f in _floating.Values) f.Window.SetStatus(message); };
    }
    private void Changed(object? sender, WorkbenchChangedEventArgs e) => Dispatcher.UIThread.Post(() => { if (!_disposed && e.Includes(WorkbenchArea.Layout | WorkbenchArea.Preferences | WorkbenchArea.Files | WorkbenchArea.Notes)) _ = _context.Run(ReconcileAsync); });
    public void ShowWorkspace()
    {
        if (_disposed)
            return;
        _shown = true;
        _emptyDesktopAnnounced = false;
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
        {
            foreach (var entry in _floating.Values) entry.Window.Restore();
        }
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
                _emptyDesktopAnnounced = false;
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
                    window.LayerChanged += (_, _) => _refreshController?.Invoke();
                    window.Closed += (_, _) =>
                    {
                        if (_disposed || window.IsTransitionClosing) return;
                        // Explorer may destroy an embedded native child. Drain the editor before
                        // recreating its container; keep the same persisted widget identity.
                        _ = _context.Run(async () =>
                        {
                            await window.FlushContentAsync();
                            if (_floating.TryGetValue(widget.Id,out var entry) && ReferenceEquals(entry.Window,window)) _floating.Remove(widget.Id);
                            await ReconcileAsync();
                        });
                    };
                    window.Show();
                }
                else if (existing.State != widget)
                {
                    existing.Window.Apply(widget);
                    _floating[widget.Id] = (existing.Window, widget);
                }
            }
            _refreshController?.Invoke();
            if (_floating.Count > 0) _emptyDesktopAnnounced = false;
            if (_floating.Count == 0 && !_emptyDesktopAnnounced)
            {
                _emptyDesktopAnnounced = true;
                OpenController();
            }
        }
        finally { _reconcileGate.Release(); }
    }
    public async Task SwitchModeAsync(WorkspaceMode mode)
    {
        await FlushAsync();
        if (mode==WorkspaceMode.Floating && _unified is not null && _context.Service.State.ActiveProfile.Widgets.All(w=>w.DisplayId is null))
            await ArrangeFloatingAsync(_unified);
        await _context.Service.SetModeAsync(mode);
        _shown = true;
        await ReconcileAsync();
    }
    private async Task ArrangeFloatingAsync(Window owner)
    {
        var screen=owner.Screens.Primary ?? owner.Screens.All.FirstOrDefault();
        if(screen is null) return;
        var area=new DisplayArea(screen.DisplayName ?? "display",screen.WorkingArea.X,screen.WorkingArea.Y,screen.WorkingArea.Width,screen.WorkingArea.Height,screen.Scaling,screen.IsPrimary);
        var profile=_context.Service.State.ActiveProfile;
        await _context.Service.SaveProfileAsync(profile with { Widgets=ViewModels.FloatingLayoutViewModel.Arrange(profile.Widgets,area) });
    }
    public async Task SetDesktopPlacementAsync(bool fixedToDesktop)
    {
        var profileId = _context.Service.State.ActiveProfile.Id;
        await FlushAsync();
        await _context.Service.SetWidgetPlacementAsync(profileId,
            fixedToDesktop ? WindowLayer.DesktopEmbedded : WindowLayer.Normal, fixedToDesktop);
        await ReconcileAsync();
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
        foreach (var entry in _floating.Values.Where(v => v.State.Layer is WindowLayer.Desktop or WindowLayer.DesktopEmbedded))
            entry.Window.ApplyLayer();
    }
    public async Task RecoverDesktopHostAsync()
    {
        await _reconcileGate.WaitAsync();
        try
        {
            if (_disposed || !_shown || _mode != WorkspaceMode.Floating)
                return;
            // Explorer can destroy a cross-process child HWND without Avalonia raising Closed.
            // Recreate only embedded containers after TaskbarCreated; ordinary windows stay put.
            foreach (var (id, entry) in _floating.Where(p => p.Value.State.Layer == WindowLayer.DesktopEmbedded).ToArray())
            {
                await entry.Window.FlushContentAsync();
                entry.Window.CloseForTransition();
                _floating.Remove(id);
            }
        }
        finally { _reconcileGate.Release(); }
        await ReconcileAsync();
        MaintainDesktopLayer();
    }
    public async Task OpenDesktopManagerAsync()
    {
        if (_disposed) return;
        if (_context.Service.State.ActiveProfile.Mode != WorkspaceMode.Floating)
            await SwitchModeAsync(WorkspaceMode.Floating);
        else
        {
            await FlushAsync();
            _shown = true;
            await ReconcileAsync();
        }
        foreach (var entry in _floating.Values) entry.Window.Restore();
        OpenController();
    }
    private void OpenController()
    {
        if (_controller is not null)
        {
            _controller.Show();
            _controller.Activate();
            return;
        }
        var window = new Window { Name = "FloatingController", Title = "DeskPilot · 自由桌面控制", Width = 420, MinWidth = 360, MinHeight = 280, MaxHeight = 480, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        _controller = window;
        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(18) };
        void Render()
        {
            panel.Children.Clear();
            panel.Children.Add(Ui.Text("自由桌面", "heading"));
            if (_floating.Count == 0)
                panel.Children.Add(Ui.Button("恢复基础组件显示", () => _context.Run(() => _context.Service.RestorePrimaryWidgetsAsync(_context.Service.State.ActiveProfile.Id)), "primary"));
            panel.Children.Add(Ui.Text("关闭此面板后组件继续显示，可从系统托盘重新打开。", "muted"));
            var minimized = _floating.Values.Count(v => v.Window.WindowState == WindowState.Minimized);
            var pinned = _floating.Values.Count(v => v.Window.LayerResult?.IsEmbedded == true);
            var requested = _floating.Values.Count(v => v.State.Layer == WindowLayer.DesktopEmbedded && v.Window.WindowState != WindowState.Minimized);
            var layerStatus = _floating.Count == 0 ? "组件均已隐藏，可在下方勾选恢复。"
                : minimized == _floating.Count ? "组件已最小化，可用下方“恢复位置与显示”恢复。"
                : requested == 0 ? "当前为可调整的普通悬浮布局。"
                : pinned == requested ? $"已附着桌面：{pinned} 个组件。"
                : $"桌面附着：{pinned}/{requested}；未成功的组件显示原因。";
            if (minimized > 0 && minimized != _floating.Count) layerStatus += $" · {minimized} 个已最小化";
            panel.Children.Add(new TextBlock { Name = "DesktopPlacementStatus", Text = layerStatus, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            var pin = Ui.Button("固定到桌面", () => _context.Run(() => SetDesktopPlacementAsync(true)), "primary");
            pin.Name = "FixDesktopLayout";
            var edit = Ui.Button("调整布局", () => _context.Run(() => SetDesktopPlacementAsync(false)), "ghost");
            edit.Name = "EditDesktopLayout";
            panel.Children.Add(Ui.Row(pin, edit));
            panel.Children.Add(Ui.Text("固定后尝试附着桌面并锁定位置；调整时暂时悬浮，可拖动和缩放，完成后再固定。", "muted"));
            var profiles = _context.Service.State.Document.Profiles;
            var select = new ComboBox { ItemsSource = profiles.Select(p => p.Name).ToArray(), SelectedIndex = Array.FindIndex(profiles, p => p.Id == _context.Service.State.Document.ActiveProfileId) };
            select.SelectionChanged += async (_, _) => { if (select.SelectedIndex >= 0 && profiles[select.SelectedIndex].Id != _context.Service.State.Document.ActiveProfileId) await _context.Run(() => SelectProfileAsync(profiles[select.SelectedIndex].Id)); };
            panel.Children.Add(Ui.Row(select, Ui.Button("返回整合工作台", () => _context.Run(() => SwitchModeAsync(WorkspaceMode.Unified)), "primary")));
            var visibility = new WrapPanel();
            panel.Children.Add(visibility);
            foreach (var widget in _context.Service.State.ActiveProfile.Widgets)
            {
                var controllerProfileId = _context.Service.State.Document.ActiveProfileId;
                var check = new CheckBox { Content = WidgetFactory.Title(_context, widget), IsChecked = widget.IsVisible, MinWidth = 150, Margin = new Thickness(0, 0, 10, 0) };
                check.IsCheckedChanged += async (_, _) => await _context.Run(async () =>
                {
                    var latest = _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == controllerProfileId)?.Widgets.FirstOrDefault(w => w.Id == widget.Id);
                    if (latest is not null)
                        await _context.Service.SaveWidgetAsync(controllerProfileId, latest with
                        {
                            IsVisible = check.IsChecked == true
                        });
                });
                visibility.Children.Add(check);
            }
            panel.Children.Add(Ui.Row(
                Ui.Button("设置 / 备份 / 恢复", () => _context.Run(() => SettingsDialog.Open(_context, this))),
                Ui.Button("恢复位置与显示", () => { foreach (var entry in _floating.Values) entry.Window.Restore(); RecoverDisplays(); return Task.CompletedTask; }, "ghost"),
                Ui.Button("重新排列组件", () => _context.Run(async () => { await FlushAsync(); await ArrangeFloatingAsync(window); }), "ghost"),
                Ui.Action("退出 DeskPilot", () => _context.Quit?.Invoke(), "ghost")));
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
        _context.Service.ChangedDetailed -= Changed;
        _unified?.CloseForTransition();
        foreach (var entry in _floating.Values)
            entry.Window.CloseForTransition();
        _floating.Clear();
        _controller?.Close();
        _controller = null;
        _unified = null;
    }
}
