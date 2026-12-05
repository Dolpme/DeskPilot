using DeskPilot.Application.Services;
using DeskPilot.Desktop.Views;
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
    private readonly ViewModels.WorkspaceViewModel _viewModel=new();
    private readonly TextBlock _status;
    private readonly ComboBox _profiles = new() { MinWidth = 95 };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Grid _body;
    private readonly Grid _support;
    private readonly ScrollViewer _supportHost;
    private readonly ScrollViewer _captureHost;
    private readonly Grid _capture;
    private readonly Border _taskPanel;
    private readonly Border _notesPanel;
    private readonly Border _calendarPanel;
    private readonly Border _filesPanel;
    private readonly Border _dockPanel;
    private double _viewportWidth, _viewportHeight;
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
        Classes.Add("glass");
        Background = Brushes.Transparent;
        TransparencyBackgroundFallback = Brushes.Transparent;
        var panel = new UnifiedWorkspaceSurface();
        DataContext=_viewModel;
        Content = panel;
        panel.FindControl<Button>("RestoreWorkspaceComponents")!.Click += async (_, _) => await context.Run(() => context.Service.RestorePrimaryWidgetsAsync(_profileId));
        panel.FindControl<Button>("ConfigureWorkspaceComponents")!.Click += async (_, _) => await context.Run(() => SettingsDialog.Open(context, presenter));
        _status=panel.FindControl<TextBlock>("WorkspaceStatus")!;
        _body=panel.FindControl<Grid>("WorkspaceBody")!;
        _support=panel.FindControl<Grid>("WorkspaceSupport")!;
        _supportHost=panel.FindControl<ScrollViewer>("WorkspaceSupportScroll")!;
        _captureHost=panel.FindControl<ScrollViewer>("WorkspaceCaptureScroll")!;
        _capture=panel.FindControl<Grid>("WorkspaceCapturePanel")!;
        _taskPanel=panel.FindControl<Border>("TasksPanel")!; _taskPanel.Child=new TaskWidget(context);
        _notesPanel=panel.FindControl<Border>("NotesPanel")!; _notesPanel.Child=new NotesWidget(context);
        _calendarPanel=panel.FindControl<Border>("CalendarPanel")!; _calendarPanel.Child=new CalendarWidget(context);
        _filesPanel=panel.FindControl<Border>("FilesPanel")!; _filesPanel.Child=new FileWidget(context);
        _dockPanel=panel.FindControl<Border>("DockPanel")!; _dockPanel.Child=new DockWidget(context);
        var controls = panel.FindControl<StackPanel>("WorkspaceCommands")!;
        ToolTip.SetTip(_profiles, "切换工作空间");
        Avalonia.Automation.AutomationProperties.SetName(_profiles, "工作空间");
        var appearance = Ui.IconButton("切换深浅主题", "ThemeIcon", () => context.Run(async () =>
        {
            var profile = context.Service.State.ActiveProfile;
            await context.Service.SaveProfileAsync(profile with { Theme = profile.Theme == "dark" ? "light" : "dark" });
        }));
        var maximize = Ui.IconButton("最大化或还原工作台", "MaximizeIcon", () =>
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return Task.CompletedTask;
        });
        foreach (var control in new Control[]
        {
            _profiles, appearance,
            Ui.Named(Ui.Button("自由桌面", () => context.Run(() => presenter.SwitchModeAsync(WorkspaceMode.Floating)), "primary"), "SwitchFloating"),
            Ui.IconButton("设置管理中心", "SettingsIcon", () => context.Run(() => SettingsDialog.Open(context, presenter))),
            Ui.IconButton("最小化工作台", "MinimizeIcon", () => { WindowState = WindowState.Minimized; return Task.CompletedTask; }),
            maximize,
            Ui.IconButton("收起到托盘", "CloseIcon", () => context.Run(async () => { await FlushAsync(); Hide(); }))
        }) controls.Children.Add(control);
        var header=panel.FindControl<Grid>("WorkspaceHeader")!;
        WindowChrome.EnableDragging(this,header);
        header.DoubleTapped+=(_,e)=>{if(WindowChrome.IsDragSurface(e.Source,header))WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};
        header.SizeChanged+=(_,_)=>
        {
            var narrow=header.Bounds.Width<1080;
            header.ColumnDefinitions=new ColumnDefinitions(narrow?"*,Auto":"*,Auto,Auto");
            header.RowDefinitions=new RowDefinitions(narrow?"Auto,Auto":"Auto");
            header.RowSpacing=narrow?8:0;
            Grid.SetRow(controls,narrow?1:0); Grid.SetColumn(controls,narrow?0:2); Grid.SetColumnSpan(controls,narrow?2:1);
        };
        WindowChrome.ClipRounded(panel.FindControl<Border>("SurfaceClip")!,22);
        // Per-pixel alpha owns the edge; a binary Win32 region would reintroduce jagged corners.
        var resizeGrip = panel.FindControl<Border>("WorkspaceResizeGrip")!;
        resizeGrip.PointerPressed += (_, e) =>
        {
            if (WindowState == WindowState.Normal && e.GetCurrentPoint(resizeGrip).Properties.IsLeftButtonPressed)
            {
                BeginResizeDrag(WindowEdge.SouthEast, e);
                e.Handled = true;
            }
        };
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) resizeGrip.IsVisible = WindowState == WindowState.Normal; };
        var scroll=panel.FindControl<ScrollViewer>("WorkspaceScroll")!;
        scroll.SizeChanged+=(_,_)=>ArrangeBody(scroll.Bounds.Width,scroll.Bounds.Height);
        context.Service.ChangedDetailed+=WorkspaceChanged;
        _profiles.SelectionChanged += async (_, _) => { if (!_loading && _profiles.SelectedIndex >= 0) { var profiles = context.Service.State.Document.Profiles; var id = profiles[_profiles.SelectedIndex].Id; if (id != context.Service.State.Document.ActiveProfileId) await context.Run(() => presenter.SelectProfileAsync(id)); } };
        _clockTimer.Tick += (_, _) => TickClock();
        Opened += async (_, _) => { TickClock(); _clockTimer.Start(); RestoreGeometry(); await context.Run(() => Motion.RevealAsync(panel, context.Service.State.Document.ReducedMotion)); };
        Closed += (_, _) => { _clockTimer.Stop(); context.Files.Refreshed -= FilesRefreshed; context.Service.ChangedDetailed -= WorkspaceChanged; };
        context.Files.Refreshed += FilesRefreshed;
        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; _ = context.Run(async () => { await FlushAsync(); Hide(); }); } };
        KeyDown += async (_, e) => { if (!e.Handled && e.Key == Key.N && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; await context.Run(() => TaskDialogs.Edit(context)); } };
        WorkspaceKeyboard.Attach(this, context);
        UpdateProfile();
    }
    private void TickClock()
    {
        _viewModel.UpdateClock(DateTime.Now);
    }
    private void WorkspaceChanged(object? sender, WorkbenchChangedEventArgs e) { if(e.Includes(WorkbenchArea.Tasks | WorkbenchArea.Dock | WorkbenchArea.Layout | WorkbenchArea.Preferences)) Dispatcher.UIThread.Post(UpdateProfile); }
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
        _viewModel.Update(state,_context.Files.Files.Length);
        if (_viewportWidth > 0) ArrangeBody(_viewportWidth, _viewportHeight);
    }
    private void ArrangeBody(double width, double height)
    {
        _viewportWidth = width; _viewportHeight = height;
        var tasks = _viewModel.TasksVisible;
        var notes = _viewModel.NotesVisible;
        var calendar = _viewModel.CalendarVisible;
        var supportVisible = tasks || notes || calendar;
        var paired = supportVisible && _viewModel.FilesVisible;
        // The support column follows the formal reference: tasks, notes, calendar.
        // Keep the complete month visible when there is room for a usable capture viewport.
        // Extremely short viewports fall back to scrolling the whole support column.
        var contentWidth = Math.Max(0, Math.Min(1600, width));
        var supportWidth = Math.Clamp(contentWidth * 0.30, 320, 440);
        _supportHost.IsVisible = supportVisible;
        _support.IsVisible = supportVisible;
        _body.Width = contentWidth;
        _body.Height = Math.Max(0, height);
        _body.HorizontalAlignment = HorizontalAlignment.Center;
        _body.VerticalAlignment = VerticalAlignment.Top;
        _body.RowDefinitions = new RowDefinitions("*");
        _body.ColumnDefinitions = paired
            ? new ColumnDefinitions(supportWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",*")
            : new ColumnDefinitions("*");
        Grid.SetRow(_supportHost, 0); Grid.SetColumn(_supportHost, 0);
        Grid.SetRow(_filesPanel, 0); Grid.SetColumn(_filesPanel, paired ? 1 : 0);
        _dockPanel.Width = contentWidth;
        _support.ColumnDefinitions = new ColumnDefinitions("*");
        _support.VerticalAlignment = VerticalAlignment.Top;
        var captureVisible = tasks || notes;
        var calendarHeight = calendar ? 380d : 0;
        var betweenSections = calendar && captureVisible ? 12d : 0;
        var betweenCaptures = tasks && notes ? 12d : 0;
        var minimumCaptureHeight = (tasks ? 230d : 0) + (notes ? 190d : 0) + betweenCaptures;
        // 128 DIP preserves the capture header and quick entry; smaller bodies use the outer scroll.
        var pinCalendar = calendar && captureVisible && height >= calendarHeight + betweenSections + 128;
        var captureHeight = !calendar || pinCalendar
            ? Math.Max(0, height - calendarHeight - betweenSections)
            : minimumCaptureHeight;
        var extra = Math.Max(0, captureHeight - minimumCaptureHeight);
        _taskPanel.Height = tasks ? 230 + (notes ? extra * 0.6 : extra) : double.NaN;
        _taskPanel.MinHeight = tasks ? 230 : 0;
        _notesPanel.Height = notes ? 190 + (tasks ? extra * 0.4 : extra) : double.NaN;
        _notesPanel.MinHeight = notes ? 190 : 0;
        _notesPanel.MaxHeight = double.PositiveInfinity;
        _calendarPanel.Height = calendar ? Math.Max(calendarHeight, captureVisible ? 0 : height) : double.NaN;
        _captureHost.IsVisible = captureVisible;
        _captureHost.Height = captureHeight;
        _capture.RowSpacing = betweenCaptures;
        _capture.RowDefinitions = new RowDefinitions(tasks && notes ? "Auto,Auto" : "Auto");
        Grid.SetRow(_taskPanel, 0);
        Grid.SetRow(_notesPanel, tasks ? 1 : 0);
        _support.RowSpacing = betweenSections;
        _support.Height = pinCalendar || !calendar || (!captureVisible && height >= calendarHeight) ? height : double.NaN;
        _support.RowDefinitions = new RowDefinitions(captureVisible && calendar ? "Auto,Auto" : "Auto");
        Grid.SetRow(_captureHost, 0);
        Grid.SetRow(_calendarPanel, captureVisible ? 1 : 0);
    }
    public void SetStatus(string status)
    {
        _viewModel.Report(status);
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
        // A save may rebuild visual children while awaiting I/O; drain the original editor set.
        foreach (var flushable in this.GetVisualDescendants().OfType<IFlushable>().ToArray())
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
