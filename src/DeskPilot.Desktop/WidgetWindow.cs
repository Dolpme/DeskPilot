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
    private readonly DispatcherTimer _geometryTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly TextBlock _title = Ui.Text("", "muted");
    private readonly TextBlock _status = Ui.Text("", "muted");
    public Guid WidgetId => _state.Id;
    public WidgetWindow(UiContext context, Guid profileId, WidgetState state)
    {
        _context = context;
        _profileId = profileId;
        _state = state;
        Title = "DeskPilot · " + WidgetFactory.Title(context, state);
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent];
        MinWidth = 240;
        MinHeight = 48;
        _widget = WidgetFactory.Create(context, state);
        var collapse = Ui.Button("−", () => context.Run(async () => { await FlushAsync(); await context.Service.SaveWidgetAsync(profileId, _state with { IsCollapsed = !_state.IsCollapsed }); }), "ghost");
        var lockButton = Ui.Button("锁", () => context.Run(() => context.Service.SaveWidgetAsync(profileId, _state with { IsLocked = !_state.IsLocked })), "ghost");
        var settings = Ui.Button("⋯", () => context.Run(EditSettings), "ghost");
        var hide = Ui.Button("×", () => context.Run(async () => { await FlushAsync(); await context.Service.SaveWidgetAsync(profileId, _state with { IsVisible = false }); }), "ghost");
        var buttons = Ui.Row(collapse, lockButton, settings, hide);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(8, 0) };
        bar.Children.Add(_title);
        _title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(buttons, 1);
        bar.Children.Add(buttons);
        bar.PointerPressed += (_, e) => { if (!_state.IsLocked && e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed && e.Source == bar) BeginMoveDrag(e); };
        _title.PointerPressed += (_, e) => { if (!_state.IsLocked && e.GetCurrentPoint(_title).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        var content = new Border { Child = _widget, Padding = new Thickness(12), Margin = new Thickness(0, 4, 0, 0) };
        var root = new Grid { RowDefinitions = new RowDefinitions("44,*,Auto"), ClipToBounds = true };
        root.Children.Add(bar);
        Grid.SetRow(content, 1);
        root.Children.Add(content);
        _status.MaxLines = 1;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.Margin = new Thickness(10, 0, 10, 5);
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);
        var grip = Ui.Text("◢", "muted");
        grip.Width = 16;
        grip.Height = 16;
        grip.HorizontalAlignment = HorizontalAlignment.Right;
        grip.VerticalAlignment = VerticalAlignment.Bottom;
        grip.Cursor = new Cursor(StandardCursorType.BottomRightCorner);
        ToolTip.SetTip(grip, "拖动调整尺寸");
        grip.PointerPressed += (_, e) => { if (!_state.IsLocked && !_state.IsCollapsed && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) BeginResizeDrag(WindowEdge.SouthEast, e); };
        Grid.SetRowSpan(grip, 3);
        root.Children.Add(grip);
        var border = Ui.Panel(root);
        border.Padding = new Thickness(3);
        Content = border;
        PositionChanged += (_, _) => QueueGeometry();
        SizeChanged += (_, _) => QueueGeometry();
        _geometryTimer.Tick += async (_, _) => { _geometryTimer.Stop(); await context.Run(SaveGeometry); };
        Opened += async (_, _) => { Apply(state); EnsureVisible(); ApplyLayer(); await context.Run(() => Motion.RevealAsync(border, context.Service.State.Document.ReducedMotion)); };
        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; _ = context.Run(async () => { await FlushAsync(); await context.Service.SaveWidgetAsync(profileId, _state with { IsVisible = false }); }); } };
        Closed += (_, _) => _geometryTimer.Stop();
        Apply(state);
    }
    public void Apply(WidgetState state)
    {
        _applying = true;
        _state = state;
        try
        {
            _title.Text = WidgetFactory.Title(_context, state) + (state.IsLocked ? " · 已锁定" : "");
            Title = "DeskPilot · " + WidgetFactory.Title(_context, state);
            _widget.IsVisible = !state.IsCollapsed;
            CanResize = !state.IsLocked && !state.IsCollapsed;
            Opacity = state.Opacity;
            Topmost = state.Layer == WindowLayer.Topmost;
            Position = new PixelPoint((int)Math.Clamp(state.X, int.MinValue, int.MaxValue), (int)Math.Clamp(state.Y, int.MinValue, int.MaxValue));
            Width = state.Width;
            Height = state.IsCollapsed ? 48 : state.Height;
        }
        finally { _applying = false; }
        if (IsVisible)
            ApplyLayer();
    }
    private void QueueGeometry()
    {
        if (_applying || _state.IsLocked || !IsVisible)
            return;
        _geometryTimer.Stop();
        _geometryTimer.Start();
    }
    private WidgetState Capture()
    {
        var screen = Screens.ScreenFromWindow(this);
        return _state with
        {
            X = Position.X,
            Y = Position.Y,
            Width = Math.Max(200, Width),
            Height = _state.IsCollapsed ? _state.Height : Math.Max(100, Height),
            DisplayId = screen?.DisplayName ?? _state.DisplayId
        };
    }
    public async Task FlushAsync()
    {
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
        _geometryTimer.Stop();
        if (_applying || !IsVisible)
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
        var displays = Screens.All.Select(s => new DisplayArea(s.DisplayName ?? $"{s.Bounds.X},{s.Bounds.Y}", s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary)).ToArray();
        var recovered = DisplayLayout.Recover(Capture(), displays);
        if (recovered != _state)
        {
            Apply(recovered);
            _ = _context.Run(() => _context.Service.SaveWidgetAsync(_profileId, recovered));
        }
    }
    public void ApplyLayer()
    {
        if (TryGetPlatformHandle() is { } handle && _context.Platform is not null)
            WindowsHost.ApplyLayer(handle.Handle, _state.Layer);
    }
    public void CloseForTransition()
    {
        _allowClose = true;
        _geometryTimer.Stop();
        Close();
    }
    public void SetStatus(string message)
    {
        _status.Text = message;
        ToolTip.SetTip(_status, message);
    }
    private async Task EditSettings()
    {
        var opacity = new Slider { Minimum = 0.35, Maximum = 1, Value = _state.Opacity };
        var layer = new ComboBox { ItemsSource = new[] { "普通窗口", "始终置顶", "保持底层（公开 API 降级）" }, SelectedIndex = (int)_state.Layer };
        var displays = Screens.All.ToArray();
        var display = new ComboBox { ItemsSource = displays.Select(s => s.DisplayName ?? "显示器").ToArray(), SelectedIndex = Array.FindIndex(displays, s => s.DisplayName == _state.DisplayId) };
        var width = new NumericUpDown { Minimum = 240, Maximum = 5000, Value = (decimal)_state.Width };
        var height = new NumericUpDown { Minimum = 100, Maximum = 5000, Value = (decimal)_state.Height };
        var locked = new CheckBox { Content = "锁定位置和尺寸", IsChecked = _state.IsLocked };
        var fields = Ui.Stack(Ui.Label("透明度", opacity), Ui.Label("窗口层级", layer), Ui.Text("底层模式保持在普通窗口之后；不嵌入壁纸与桌面图标之间。", "muted"), Ui.Label("显示器", display), Ui.Row(Ui.Label("宽度（DIP）", width), Ui.Label("高度（DIP）", height)), locked,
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
