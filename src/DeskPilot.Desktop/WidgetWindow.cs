using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Core.Workspaces;
using DeskPilot.Windows;
using DeskPilot.Desktop.Widgets;

namespace DeskPilot.Desktop;

public sealed class WidgetWindow : Window
{
    private readonly UiContext _context;
    private readonly Guid _profileId;
    private readonly Control _widget;
    private WidgetState _state;
    private bool _applying;
    private bool _allowClose;
    private nint _layerHandle;
    public WindowLayerResult? LayerResult { get; private set; }
    public event EventHandler? LayerChanged;
    public bool IsTransitionClosing => _allowClose;
    private readonly DispatcherTimer _geometryTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly SemaphoreSlim _geometryGate = new(1, 1);
    private Task _displayRecovery = Task.CompletedTask;
    private readonly TextBlock _title;
    private readonly TextBlock _status;
    private readonly TextBlock _summary;
    private readonly ICollapsedSummarySource? _summarySource;
    private readonly MenuItem _lockAction;
    private string? _layerMessage;
    private bool _closed;
    private readonly Border _content;
    private readonly Control _surface;
    public Guid WidgetId => _state.Id;
    public WidgetWindow(UiContext context, Guid profileId, WidgetState state)
    {
        _context = context;
        _profileId = profileId;
        _state = state;
        Title = "DeskPilot · " + WidgetFactory.Title(context, state);
        SystemDecorations = SystemDecorations.None;
        // Isolated verification exposes top-level widgets to Windows accessibility tools.
        ShowInTaskbar = context.IsolatedRun;
        // Per-pixel alpha keeps rounded edges antialiased. A native GDI region is
        // binary, and whole-window acrylic fills the transparent corner pixels.
        TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        TransparencyBackgroundFallback = Brushes.Transparent;
        Classes.Add("glass");
        MinWidth = state.Kind == WidgetKind.FileBrowser ? 430 : 350;
        MinHeight = 72;
        _widget = WidgetFactory.Create(context, state);
        _widget.Classes.Add("floating-content");
        var surface = new Views.FloatingWidgetSurface();
        _surface = surface;
        _title = surface.FindControl<TextBlock>("WidgetTitle")!;
        var kindIcon = state.Kind switch { WidgetKind.Todo => "TaskIcon", WidgetKind.Notes => "NoteIcon", WidgetKind.Calendar => "CalendarIcon", WidgetKind.AppDock => "DockIcon", _ => "FolderIcon" };
        surface.FindControl<PathIcon>("WidgetKindIcon")!.Data = (Geometry)this.FindResource(kindIcon)!;
        _status = surface.FindControl<TextBlock>("WidgetStatus")!;
        _content = surface.FindControl<Border>("WidgetContent")!;
        _summary = surface.FindControl<TextBlock>("WidgetSummary")!;
        _summarySource = _widget as ICollapsedSummarySource;
        if (_summarySource is not null) _summarySource.SummaryChanged += SummaryChanged;
        if (state.Kind == WidgetKind.AppDock)
        {
            surface.FindControl<Grid>("WidgetLayout")!.RowDefinitions[0].Height = new GridLength(32);
            _content.Padding = new Thickness(10, 2, 10, 6);
        }
        _content.Child = _widget;
        WindowChrome.ClipRounded(surface.FindControl<Border>("FloatingSurfaceClip")!, 16);
        WindowChrome.EnableDragging(this, surface.FindControl<Grid>("WidgetHeader")!, () => _state.IsLocked);
        WindowChrome.EnableDragging(this, _summary, () => _state.IsLocked);
        surface.FindControl<Button>("WidgetCollapse")!.Click += async (_, _) => await context.Run(ToggleCollapsedAsync);
        surface.FindControl<Button>("WidgetLockToggle")!.Click += async (_, _) => await context.Run(ToggleLockAsync);
        surface.FindControl<Button>("WidgetHideButton")!.Click += async (_, _) => await context.Run(HideAsync);
        var more = surface.FindControl<Button>("WidgetMore")!;
        _lockAction = Command("WidgetLock", "锁定位置和尺寸", ToggleLockAsync);
        var actions = new List<Control>
        {
            _lockAction,
            Command("WidgetMinimize", "最小化组件", async () => { await FlushAsync(); ReleaseLayer(); WindowState = WindowState.Minimized; }),
            Command("WidgetSettings", "组件设置", EditSettings),
            Command("WidgetHide", "隐藏组件", HideAsync)
        };
        if (context.ManageDesktop is not null)
        {
            actions.Add(new Separator());
            actions.Add(Command("WidgetManageDesktop", "管理自由桌面", () => context.ManageDesktop()));
        }
        if (context.SwitchMode is not null)
            actions.Add(Command("WidgetUnified", "返回整合工作台", () => context.SwitchMode(WorkspaceMode.Unified)));
        var menu = new ContextMenu { ItemsSource = actions };
        more.ContextMenu = menu;
        more.Click += (_, _) => menu.Open(more);
        var grip = surface.FindControl<PathIcon>("WidgetResizeGrip")!;
        grip.PointerPressed += (_, e) => { if (!_state.IsLocked && !_state.IsCollapsed && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) BeginResizeDrag(WindowEdge.SouthEast, e); };
        SizeChanged += (_, _) =>
        {
            foreach (var size in new[] { "compact", "standard", "expanded" }) _surface.Classes.Remove(size);
            _surface.Classes.Add(Width < 440 ? "compact" : Width < 700 ? "standard" : "expanded");
        };
        Content = surface;
        PositionChanged += (_, _) => QueueGeometry();
        SizeChanged += (_, _) => QueueGeometry();
        _geometryTimer.Tick += async (_, _) => { _geometryTimer.Stop(); await context.Run(SaveGeometry); };
        Opened += async (_, _) => { Apply(state); EnsureVisible(); ApplyLayer(); await context.Run(() => Motion.RevealAsync(surface, context.Service.State.Document.ReducedMotion)); };
        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; _ = context.Run(async () => { await FlushAsync(); await context.Service.SaveWidgetAsync(profileId, _state with { IsVisible = false }); }); } };
        Closed += (_, _) => { _closed = true; _geometryTimer.Stop(); if (_summarySource is not null) _summarySource.SummaryChanged -= SummaryChanged; ReleaseLayer(); };
        WorkspaceKeyboard.Attach(this, context);
        Apply(state);
    }
    public void Apply(WidgetState state)
    {
        _applying = true;
        _state = state;
        try
        {
            // Avalonia positions top-level windows in screen coordinates. Detach before
            // applying saved geometry so a child HWND cannot interpret it as client coordinates.
            ReleaseLayer();
            _title.Text = WidgetFactory.Title(_context, state);
            ToolTip.SetTip(_title, _title.Text + "\n" + (state.IsLocked ? "位置已锁定，可从更多操作解锁。" : "拖动标题移动组件。"));
            Title = "DeskPilot · " + WidgetFactory.Title(_context, state);
            _content.IsVisible = !state.IsCollapsed;
            _status.IsVisible = !string.IsNullOrWhiteSpace(_status.Text);
            _summary.IsVisible = state.IsCollapsed;
            UpdateSummary();
            _surface.FindControl<PathIcon>("WidgetCollapseIcon")!.Data = (Geometry)this.FindResource(state.IsCollapsed ? "ExpandIcon" : "CollapseIcon")!;
            var lockLabel = state.IsLocked ? "解锁位置和尺寸" : "锁定位置和尺寸";
            _lockAction.Header = lockLabel;
            Avalonia.Automation.AutomationProperties.SetName(_lockAction, lockLabel);
            var lockButton = _surface.FindControl<Button>("WidgetLockToggle")!;
            ToolTip.SetTip(lockButton, lockLabel);
            Avalonia.Automation.AutomationProperties.SetName(lockButton, lockLabel);
            if (state.IsLocked) lockButton.Classes.Add("locked");
            else lockButton.Classes.Remove("locked");
            _surface.FindControl<PathIcon>("WidgetLockIcon")!.Data = (Geometry)this.FindResource(state.IsLocked ? "LockIcon" : "UnlockIcon")!;
            var collapseButton = _surface.FindControl<Button>("WidgetCollapse")!;
            var collapseLabel = state.IsCollapsed ? "展开组件" : "折叠组件";
            ToolTip.SetTip(collapseButton, collapseLabel);
            Avalonia.Automation.AutomationProperties.SetName(collapseButton, collapseLabel);
            _surface.FindControl<PathIcon>("WidgetResizeGrip")!.IsVisible = !state.IsLocked && !state.IsCollapsed;
            MinHeight = state.IsCollapsed ? CollapsedHeight : ExpandedMinHeight;
            CanResize = !state.IsLocked && !state.IsCollapsed;
            Opacity = state.Opacity;
            Topmost = state.Layer == WindowLayer.Topmost;
            Position = new PixelPoint((int)Math.Clamp(state.X, int.MinValue, int.MaxValue), (int)Math.Clamp(state.Y, int.MinValue, int.MaxValue));
            Width = state.Width;
            Height = state.IsCollapsed ? CollapsedHeight : Math.Max(MinHeight, state.Height);
        }
        finally { _applying = false; }
        if (IsVisible)
            ApplyLayer();
    }
    private void QueueGeometry()
    {
        if (_applying || _state.IsLocked || !IsVisible || WindowState == WindowState.Minimized)
            return;
        _geometryTimer.Stop();
        _geometryTimer.Start();
    }
    private WidgetState Capture()
    {
        if (WindowState == WindowState.Minimized) return _state;
        var screen = Screens.ScreenFromWindow(this);
        var position = Position;
        if (TryGetPlatformHandle() is { } handle && WindowsHost.TryGetScreenPosition(handle.Handle, out var x, out var y))
            position = new PixelPoint(x, y);
        return _state with
        {
            X = position.X,
            Y = position.Y,
            Width = Math.Max(200, Width),
            Height = _state.IsCollapsed ? _state.Height : Math.Max(100, Height),
            DisplayId = screen?.DisplayName ?? _state.DisplayId
        };
    }
    public async Task FlushAsync()
    {
        await _displayRecovery;
        await FlushContentAsync();
        await SaveGeometry();
    }
    public async Task FlushContentAsync()
    {
        if (_widget is IFlushable flushable)
            await flushable.FlushAsync();
    }
    private async Task SaveGeometry()
    {
        await _geometryGate.WaitAsync();
        try { await SaveGeometryOnce(); }
        finally { _geometryGate.Release(); }
    }
    private async Task SaveGeometryOnce()
    {
        _geometryTimer.Stop();
        if (_applying || !IsVisible || WindowState == WindowState.Minimized)
            return;
        var captured = Capture();
        var latest = _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == _profileId)?.Widgets.FirstOrDefault(w => w.Id == _state.Id);
        if (latest is null)
            return;
        if (!latest.IsVisible || latest.X != _state.X || latest.Y != _state.Y || latest.Width != _state.Width || latest.Height != _state.Height || latest.DisplayId != _state.DisplayId)
            return;
        captured = latest with { X = captured.X, Y = captured.Y, Width = captured.Width, Height = captured.Height, DisplayId = captured.DisplayId };
        if (captured == latest)
            return;
        _state = captured;
        await _context.Service.SaveWidgetAsync(_profileId, captured);
    }
    public void EnsureVisible()
    {
        if (WindowState == WindowState.Minimized) return;
        var displays = Screens.All.Select(s => new DisplayArea(s.DisplayName ?? $"{s.Bounds.X},{s.Bounds.Y}", s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary)).ToArray();
        var recovered = DisplayLayout.Recover(Capture(), displays);
        if (recovered != _state)
        {
            Apply(recovered);
            _displayRecovery = _context.Service.SaveWidgetAsync(_profileId, recovered);
            _ = _context.Run(() => _displayRecovery);
        }
    }
    public void ApplyLayer()
    {
        if (WindowState == WindowState.Minimized) return;
        var applying = _applying;
        _applying = true;
        try
        {
            var result = new WindowLayerResult(false, "当前环境未提供桌面附着，保持普通悬浮。");
            if (TryGetPlatformHandle() is { } handle && _context.Platform is not null)
            {
                if (_layerHandle != 0 && _layerHandle != handle.Handle) _context.Platform.ReleaseWindow(_layerHandle);
                _layerHandle = handle.Handle;
                result = _context.Platform.ApplyWindowLayer(handle.Handle, _state.Layer);
            }
            var previousLayerMessage = _layerMessage;
            _layerMessage = _state.Layer == WindowLayer.DesktopEmbedded && !result.IsEmbedded ? result.Message : null;
            if (_layerMessage is not null) SetStatus(_layerMessage);
            else if (previousLayerMessage is not null && _status.Text == previousLayerMessage) SetStatus("");
            if (LayerResult != result)
            {
                LayerResult = result;
                _context.Trace?.Invoke($"Window layer: widget={WidgetId}; requested={_state.Layer}; embedded={result.IsEmbedded}; {result.Message}");
                LayerChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally { _applying = applying; }
    }
    private void ReleaseLayer()
    {
        if (_layerHandle!=0) _context.Platform?.ReleaseWindow(_layerHandle);
        _layerHandle=0;
        if (LayerResult is not null) { LayerResult = null; LayerChanged?.Invoke(this, EventArgs.Empty); }
    }
    public void Restore()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
            Apply(_state);
        }
        Show(); EnsureVisible(); ApplyLayer();
    }
    public void CloseForTransition()
    {
        ReleaseLayer();
        _allowClose = true;
        _geometryTimer.Stop();
        Close();
    }
    public void SetStatus(string message)
    {
        _status.Text = message;
        _status.IsVisible = !string.IsNullOrWhiteSpace(message);
        MinHeight = _state.IsCollapsed ? CollapsedHeight : ExpandedMinHeight;
        if (_state.IsCollapsed) Height = CollapsedHeight;
        else if (Height < MinHeight) Height = MinHeight;
        ToolTip.SetTip(_status, message);
    }
    // Keep a fallback/error row from consuming the compact Dock's launcher area.
    private double ExpandedMinHeight => (_state.Kind switch { WidgetKind.AppDock => 104, WidgetKind.Calendar => 440, WidgetKind.FileBrowser => 420, _ => 300 })
        + (_state.Kind == WidgetKind.AppDock && _status.IsVisible ? 24 : 0);
    private double CollapsedHeight => _status.IsVisible ? 100 : 72;
    private void SummaryChanged(object? sender, EventArgs e)
    {
        if (_closed) return;
        if (Dispatcher.UIThread.CheckAccess()) UpdateSummary();
        else Dispatcher.UIThread.Post(() => { if (!_closed) UpdateSummary(); });
    }
    private void UpdateSummary()
    {
        var text = _summarySource?.CollapsedSummary ?? WidgetFactory.Title(_context, _state);
        _summary.Text = text;
        ToolTip.SetTip(_summary, text);
    }
    private MenuItem Command(string name, string label, Func<Task> action)
    {
        var item = new MenuItem { Name = name, Header = label };
        Avalonia.Automation.AutomationProperties.SetName(item, label);
        item.Click += async (_, _) => await _context.Run(action);
        return item;
    }
    private WidgetState? CurrentState() => _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == _profileId)?.Widgets.FirstOrDefault(w => w.Id == WidgetId);
    private async Task ToggleCollapsedAsync()
    {
        await FlushAsync();
        if (CurrentState() is { } current)
            await _context.Service.SaveWidgetAsync(_profileId, current with { IsCollapsed = !current.IsCollapsed });
    }
    private async Task ToggleLockAsync()
    {
        await FlushAsync();
        if (CurrentState() is { } current)
            await _context.Service.SaveWidgetAsync(_profileId, current with { IsLocked = !current.IsLocked });
    }
    private async Task HideAsync()
    {
        await FlushAsync();
        if (CurrentState() is { } current)
            await _context.Service.SaveWidgetAsync(_profileId, current with { IsVisible = false });
    }
    private async Task EditSettings()
    {
        var opacity = new Slider { Minimum = 0.35, Maximum = 1, Value = _state.Opacity };
        var layer = new ComboBox { ItemsSource = new[] { "普通窗口", "始终置顶", "普通悬浮 · 置底", "桌面嵌入（兼容时）" }, SelectedIndex = (int)_state.Layer };
        var displays = Screens.All.ToArray();
        var display = new ComboBox { ItemsSource = displays.Select(s => s.DisplayName ?? "显示器").ToArray(), SelectedIndex = Array.FindIndex(displays, s => s.DisplayName == _state.DisplayId) };
        var width = new NumericUpDown { Minimum = 240, Maximum = 5000, Value = (decimal)_state.Width };
        var height = new NumericUpDown { Minimum = 100, Maximum = 5000, Value = (decimal)_state.Height };
        var locked = new CheckBox { Content = "锁定位置和尺寸", IsChecked = _state.IsLocked };
        var fields = Ui.Stack(Ui.Label("透明度", opacity), Ui.Label("窗口层级", layer), Ui.Text("桌面嵌入使用 Explorer 宿主附着；宿主缺失或 DPI 不兼容时恢复普通悬浮，并显示原因。置底仅控制普通窗口顺序。", "muted"), Ui.Label("显示器", display), Ui.Row(Ui.Label("宽度（DIP）", width), Ui.Label("高度（DIP）", height)), locked,
            Ui.Button("工作空间设置", () => _context.Run(async () => { if (_context.OpenSettings is not null) await _context.OpenSettings(); }), "ghost"));
        var dialog = Dialogs.Form("组件设置", fields, async () =>
        {
            var widget = Capture() with
            {
                Opacity = opacity.Value,
                Layer = (WindowLayer)layer.SelectedIndex,
                IsLocked = locked.IsChecked == true,
                Width = (double)(width.Value ?? 360),
                Height = (double)(height.Value ?? 400)
            };
            if (display.SelectedIndex >= 0)
            {
                var selected = displays[display.SelectedIndex];
                if (widget.DisplayId != selected.DisplayName)
                    widget = widget with
                    {
                        X = selected.WorkingArea.X + 20,
                        Y = selected.WorkingArea.Y + 20,
                        DisplayId = selected.DisplayName
                    };
            }
            await _context.Service.SaveWidgetAsync(_profileId, widget);
        }, out _);
        await _context.ShowDialog(dialog, this);
    }
}
