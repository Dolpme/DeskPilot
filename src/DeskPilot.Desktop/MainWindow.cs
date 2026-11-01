using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop.Widgets;
using Avalonia.VisualTree;

namespace DeskPilot.Desktop;

public sealed class MainWindow : Window
{
    private readonly UiContext _context;
    private readonly WorkspacePresenter _presenter;
    private readonly Guid _profileId;
    private readonly TextBlock _clock = Ui.Text("", size: 32);
    private readonly TextBlock _date = Ui.Text("", "muted");
    private readonly TextBlock _status = Ui.Text("本地 SQLite · 文件只读 · 离线可用", "muted");
    private readonly ComboBox _profiles = new() { MinWidth = 95 };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Grid _body = new() { ColumnSpacing = 14, RowSpacing = 14 };
    private readonly Grid _support = new() { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("1.05*,1*"), ColumnSpacing = 12, RowSpacing = 12 };
    private readonly Border _taskPanel;
    private readonly Border _notesPanel;
    private readonly Border _calendarPanel;
    private readonly Border _filesPanel;
    private readonly Border _dockPanel;
    private readonly TextBlock _summary = Ui.Text("", "muted");
    private bool _loading;
    private bool _allowClose;
    public MainWindow(UiContext context, WorkspacePresenter presenter)
    {
        _context = context;
        _presenter = presenter;
        _profileId = context.Service.State.Document.ActiveProfileId;
        Title = "DeskPilot · 个人桌面工作台";
        Width = 1340;
        Height = 900;
        MinWidth = 860;
        MinHeight = 620;
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var brand = Ui.Stack(Ui.Text("DESKPILOT", size: 23), Ui.Text("让桌面，回到有序。", "muted"));
        var mark = new PathIcon { Data = Geometry.Parse("M2,2 L23,14 L2,26 L7,14 Z"), Foreground = new SolidColorBrush(Color.Parse("#E5A07B")), Width = 27, Height = 30, Margin = new Thickness(0, 0, 12, 0) };
        var branding = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        branding.Children.Add(mark);
        branding.Children.Add(brand);
        branding.PointerPressed += (_, e) => { if (e.GetCurrentPoint(branding).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        var clockPanel = Ui.Stack(_clock, _date);
        clockPanel.PointerPressed += (_, e) => { if (e.GetCurrentPoint(clockPanel).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        var mode = Ui.Named(Ui.Button("自由桌面 ↗", () => context.Run(() => presenter.SwitchModeAsync(WorkspaceMode.Floating)), "primary"), "SwitchFloating");
        var appearance = Ui.Button("◐", () => context.Run(async () => { var p = context.Service.State.ActiveProfile; await context.Service.SaveProfileAsync(p with { Theme = p.Theme == "dark" ? "light" : "dark" }); }), "ghost");
        ToolTip.SetTip(appearance, "切换深浅主题");
        var controls = Ui.Row(_profiles, appearance, mode, Ui.Button("设置", () => context.Run(() => SettingsDialog.Open(context, presenter)), "ghost"), Ui.Action("—", () => WindowState = WindowState.Minimized, "ghost"), Ui.Button("×", () => context.Run(async () => { await FlushAsync(); Hide(); context.Report("DeskPilot 已收起到系统托盘，提醒继续运行。"); }), "ghost"));
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 22 };
        header.Children.Add(branding);
        Grid.SetColumn(clockPanel, 1);
        header.Children.Add(clockPanel);
        Grid.SetColumn(controls, 2);
        header.Children.Add(controls);
        header.SizeChanged += (_, _) =>
        {
            var narrow = header.Bounds.Width < 1100;
            header.ColumnDefinitions = new ColumnDefinitions(narrow ? "*,Auto" : "*,Auto,Auto");
            header.RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
            header.RowSpacing = narrow ? 10 : 0;
            Grid.SetRow(controls, narrow ? 1 : 0);
            Grid.SetColumn(controls, narrow ? 0 : 2);
            Grid.SetColumnSpan(controls, narrow ? 2 : 1);
        };
        branding.DoubleTapped += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        _taskPanel = Ui.Panel(new TaskWidget(context));
        _notesPanel = Ui.Panel(new NotesWidget(context));
        _calendarPanel = Ui.Panel(new CalendarWidget(context));
        _filesPanel = Ui.Panel(new FileWidget(context));
        _dockPanel = Ui.Panel(new DockWidget(context));
        _dockPanel.MaxHeight = 130;
        Grid.SetColumnSpan(_taskPanel, 2);
        _support.Children.Add(_taskPanel);
        Grid.SetRow(_notesPanel, 1);
        _support.Children.Add(_notesPanel);
        Grid.SetRow(_calendarPanel, 1);
        Grid.SetColumn(_calendarPanel, 1);
        _support.Children.Add(_calendarPanel);
        _body.Children.Add(_support);
        _body.Children.Add(_filesPanel);
        var scroll = Ui.Scroll(_body);
        scroll.SizeChanged += (_, _) => ArrangeBody(scroll.Bounds.Width, scroll.Bounds.Height);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(22), RowSpacing = 14 };
        root.Children.Add(header);
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Grid.SetRow(_dockPanel, 2);
        root.Children.Add(_dockPanel);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _status.MaxLines = 1;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        footer.Children.Add(_status);
        Grid.SetColumn(_summary, 1);
        footer.Children.Add(_summary);
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);
        var panel = Ui.Panel(root);
        panel.Padding = new Thickness(0);
        panel.CornerRadius = new CornerRadius(22);
        Content = panel;
        _profiles.SelectionChanged += async (_, _) => { if (!_loading && _profiles.SelectedIndex >= 0) { var profiles = context.Service.State.Document.Profiles; var id = profiles[_profiles.SelectedIndex].Id; if (id != context.Service.State.Document.ActiveProfileId) await context.Run(() => presenter.SelectProfileAsync(id)); } };
        _clockTimer.Tick += (_, _) => TickClock();
        Opened += async (_, _) => { TickClock(); _clockTimer.Start(); RestoreGeometry(); await context.Run(() => Motion.RevealAsync(panel, context.Service.State.Document.ReducedMotion)); };
        Closed += (_, _) => { _clockTimer.Stop(); context.Files.Refreshed -= FilesRefreshed; };
        context.Files.Refreshed += FilesRefreshed;
        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; _ = context.Run(async () => { await FlushAsync(); Hide(); }); } };
        KeyDown += async (_, e) => { if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control)) { e.Handled = true; await context.Run(() => TaskDialogs.Edit(context)); } if (e.Key == Key.F5) { e.Handled = true; await context.Run(() => context.Files.RefreshAsync()); } };
        UpdateProfile();
    }
    private void TickClock()
    {
        _clock.Text = DateTime.Now.ToString("HH:mm");
        _date.Text = DateTime.Now.ToString("M月d日 dddd");
    }
    private void FilesRefreshed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(UpdateProfile);
    public void UpdateProfile()
    {
        var state = _context.Service.State;
        var p = state.ActiveProfile;
        _loading = true;
        _profiles.ItemsSource = state.Document.Profiles.Select(p => p.Name).ToArray();
        _profiles.SelectedIndex = Array.FindIndex(state.Document.Profiles, x => x.Id == p.Id);
        _loading = false;
        Opacity = p.Opacity;
        _clock.IsVisible = _date.IsVisible = state.Document.ShowClock;
        bool Visible(WidgetKind kind) => p.Widgets.Any(w => w.Kind == kind && w.IsVisible && w.NoteId is null);
        _taskPanel.IsVisible = Visible(WidgetKind.Todo);
        _notesPanel.IsVisible = Visible(WidgetKind.Notes);
        _calendarPanel.IsVisible = Visible(WidgetKind.Calendar);
        _filesPanel.IsVisible = Visible(WidgetKind.FileBrowser);
        _dockPanel.IsVisible = Visible(WidgetKind.AppDock);
        _summary.Text = $"{state.Tasks.Count(t => !t.IsCompleted)} 项待办 · {_context.Files.Files.Length} 项文件";
    }
    private void ArrangeBody(double width, double height)
    {
        if (width > 1050)
        {
            _body.ColumnDefinitions = new ColumnDefinitions("0.95*,1.2*");
            _body.RowDefinitions = new RowDefinitions("*");
            Grid.SetRow(_support, 0);
            Grid.SetColumn(_support, 0);
            Grid.SetRow(_filesPanel, 0);
            Grid.SetColumn(_filesPanel, 1);
            _body.Height = Math.Max(580, height);
        }
        else
        {
            _body.ColumnDefinitions = new ColumnDefinitions("*");
            _body.RowDefinitions = new RowDefinitions("650,600");
            Grid.SetColumn(_support, 0);
            Grid.SetRow(_support, 0);
            Grid.SetColumn(_filesPanel, 0);
            Grid.SetRow(_filesPanel, 1);
            _body.Height = 1264;
        }
    }
    public void SetStatus(string status)
    {
        _status.Text = status;
        ToolTip.SetTip(_status, status);
    }
    public async Task FlushAsync()
    {
        await FlushContentAsync();
        if (WindowState == WindowState.Normal)
        {
            var p = _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == _profileId);
            if (p is null)
                return;
            var old = p.UnifiedWindow;
            var placement = new WidgetState(old?.Id ?? Guid.NewGuid(), WidgetKind.FileBrowser, Position.X, Position.Y, Math.Max(200, Width), Math.Max(100, Height), DisplayId: Screens.ScreenFromWindow(this)?.DisplayName);
            if (old != placement)
                await _context.Service.SaveUnifiedGeometryAsync(_profileId, placement);
        }
    }
    public async Task FlushContentAsync()
    {
        foreach (var flushable in this.GetVisualDescendants().OfType<IFlushable>())
            await flushable.FlushAsync();
    }
    private void RestoreGeometry()
    {
        if (_context.Service.State.ActiveProfile.UnifiedWindow is not { } saved)
            return;
        var displays = Screens.All.Select(s => new DisplayArea(s.DisplayName ?? "display", s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary)).ToArray();
        var recovered = DisplayLayout.Recover(saved, displays);
        Position = new PixelPoint((int)recovered.X, (int)recovered.Y);
        MinWidth = Math.Min(860, recovered.Width);
        MinHeight = Math.Min(620, recovered.Height);
        Width = recovered.Width;
        Height = recovered.Height;
    }
    public void EnsureVisible()
    {
        if (WindowState != WindowState.Normal)
            return;
        var saved = _context.Service.State.Document.Profiles.First(p => p.Id == _profileId).UnifiedWindow;
        var current = new WidgetState(saved?.Id ?? Guid.NewGuid(), WidgetKind.FileBrowser, Position.X, Position.Y, Width, Height,
            DisplayId: Screens.ScreenFromWindow(this)?.DisplayName);
        var displays = Screens.All.Select(s => new DisplayArea(s.DisplayName ?? "display", s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary)).ToArray();
        var recovered = DisplayLayout.Recover(current, displays);
        MinWidth = Math.Min(860, recovered.Width);
        MinHeight = Math.Min(620, recovered.Height);
        Width = recovered.Width;
        Height = recovered.Height;
        Position = new PixelPoint((int)recovered.X, (int)recovered.Y);
    }
    public void CloseForTransition()
    {
        _allowClose = true;
        Close();
    }
}
