using Avalonia;
using DeskPilot.Application.Abstractions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using DeskPilot.Application.Services;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class ComponentExperienceTests : IDisposable
{
    [AvaloniaFact]
    public async Task FileDrag_StartsEvenWhenButtonHandlesPointerPress()
    {
        var source = new Button { Content = "真实文件引用" };
        var requests = 0;
        var enable = typeof(App).Assembly.GetType("DeskPilot.Desktop.DragSupport")!.GetMethod("Enable")!;
        enable.Invoke(null, [source, (Func<string>)(() => { requests++; return "deskpilot:file:C:\\test.pdf"; })]);
        var window = new Window { Content = source, Width = 400, Height = 300 }; window.Show(); window.UpdateLayout();
        try
        {
            var start = source.TranslatePoint(new Point(10, 10), window)!.Value;
            window.MouseDown(start, Avalonia.Input.MouseButton.Left);
            window.MouseMove(start + new Vector(50, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
            await Task.Delay(30);
            Assert.Equal(1, requests);
        }
        finally { window.MouseUp(new Point(80, 40), Avalonia.Input.MouseButton.Left); window.Close(); }
    }
    [AvaloniaFact]
    public void DragEnabledButton_StillClicksWithoutStartingDragBelowThreshold()
    {
        var source = new Button { Content = "入口" }; var requests = 0; var clicks = 0;
        source.Click += (_, _) => clicks++;
        typeof(App).Assembly.GetType("DeskPilot.Desktop.DragSupport")!.GetMethod("Enable")!
            .Invoke(null, [source, (Func<string>)(() => { requests++; return "deskpilot:launcher:test"; })]);
        var window = new Window { Content = source, Width = 400, Height = 300 }; window.Show(); window.UpdateLayout();
        try
        {
            var point = source.TranslatePoint(new Point(10, 10), window)!.Value;
            window.MouseDown(point, Avalonia.Input.MouseButton.Left);
            window.MouseMove(point + new Vector(2, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
            window.MouseUp(point + new Vector(2, 0), Avalonia.Input.MouseButton.Left);
            Assert.Equal(0, requests); Assert.Equal(1, clicks);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task UnifiedHeader_BlankAreaIsHitTestableAndButtonsAreExcludedFromDragging()
    {
        using var service = await Open(); using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single(); window.UpdateLayout();
        var header = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "WorkspaceHeader");
        await Task.Delay(200); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var hit = header.InputHitTest(new Point(400, 20));
        Assert.NotNull(hit);
        var method = typeof(App).Assembly.GetType("DeskPilot.Desktop.WindowChrome")!.GetMethod("IsDragSurface")!;
        Assert.Equal(true, method.Invoke(null, [hit, header]));
        var button = header.GetVisualDescendants().OfType<Button>().First();
        Assert.Equal(false, method.Invoke(null, [button, header]));
        var outside = new TextBlock { Text = "outside title bar" };
        Assert.Equal(false, method.Invoke(null, [outside, header]));
    }
    [AvaloniaFact]
    public async Task UnifiedHiddenComponents_ReflowIntoAvailableSpace()
    {
        using var service = await Open();
        var profile = service.State.ActiveProfile;
        await service.SaveProfileAsync(profile with { Widgets = profile.Widgets.Select(w => w with
        {
            IsVisible = w.Kind is DeskPilot.Core.Workspaces.WidgetKind.Notes
        }).ToArray() });
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single(); window.UpdateLayout(); await Task.Delay(80); window.UpdateLayout();
        var support = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "WorkspaceSupport");
        var notes = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NotesPanel");
        var body = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "WorkspaceBody");
        Assert.True(notes.Bounds.Width >= body.Bounds.Width - 2, $"notes={notes.Bounds}; body={body.Bounds}");
        Assert.Equal(0, Grid.GetRow(notes)); Assert.Single(support.RowDefinitions);
    }
    [AvaloniaFact]
    public void DialogBackground_IsOpaqueInBothThemes()
    {
        foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
        {
            var window = new Window { RequestedThemeVariant = theme, Width = 400, Height = 300 };
            window.Show();
            try { Assert.Equal((byte)255, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(window.Background).Color.A); }
            finally { window.Close(); }
        }
    }
    [AvaloniaTheory]
    [InlineData(false, "#38EEB083")]
    [InlineData(true, "#24A45B30")]
    public void FileGroupHeader_StretchesAndUsesWarmSemanticBackgroundWhenExpanded(bool light, string color)
    {
        var group = new Expander { Header = "分类", Content = new TextBlock { Text = "内容" }, IsExpanded = true };
        group.Classes.Add("filegroup");
        var window = new Window { Content = group, RequestedThemeVariant = light ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark, Width = 600, Height = 300 }; window.Show(); window.UpdateLayout();
        try
        {
            var header = group.GetVisualDescendants().OfType<ToggleButton>().Single();
            Assert.True(header.Bounds.Width >= group.Bounds.Width - 4, $"Header={header.Bounds}; group={group.Bounds}");
            Assert.Equal(Avalonia.Media.Color.Parse(color), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(header.Background).Color);
        }
        finally { window.Close(); }
    }
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotR2Components", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "test.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync(); return service;
    }
    [AvaloniaFact]
    public async Task EmptyNotes_ShowsCreateActionWithoutDisabledEditor()
    {
        using var service = await Open();
        var widget = new NotesWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = widget, Width = 360, Height = 400 }; window.Show();
        try
        {
            Assert.DoesNotContain(widget.GetVisualDescendants().OfType<TextBox>(), t => t.IsEffectivelyVisible && !t.IsEnabled);
            Assert.Contains(widget.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, "创建便签"));
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task Dock_UsesHorizontalScrollingAtCompactWidth()
    {
        using var service = await Open();
        for (var i = 0; i < 8; i++) await service.SaveLauncherAsync(new(Guid.NewGuid(), "入口" + i, "https://example.com/" + i));
        var widget = new DockWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = widget, Width = 400, Height = 180 }; window.Show();
        try
        {
            var scroll = widget.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.Equal(ScrollBarVisibility.Auto, scroll.HorizontalScrollBarVisibility);
            Assert.Equal(ScrollBarVisibility.Disabled, scroll.VerticalScrollBarVisibility);
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task FloatingChrome_ClipsSurfaceAndOffersMinimizeAtEverySize()
    {
        using var service = await Open(); var context = new UiContext(service, new WindowsFileCatalog());
        var state = service.State.ActiveProfile.Widgets.First(w => w.Kind == DeskPilot.Core.Workspaces.WidgetKind.Calendar);
        var window = new WidgetWindow(context, service.State.ActiveProfile.Id, state); window.Show();
        try
        {
            foreach (var size in new[] { (360d, 440d), (520d, 580d), (760d, 720d) })
            {
                window.Width = size.Item1; window.Height = size.Item2; window.UpdateLayout(); await Task.Delay(20);
                var more = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WidgetMore");
                more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(20);
                var menu = Assert.IsType<ContextMenu>(more.ContextMenu); Assert.True(menu.IsOpen);
                Assert.Contains(menu.Items.OfType<MenuItem>(), item => item.Name == "WidgetMinimize" && item.IsEffectivelyVisible);
                menu.Close();
                Assert.NotNull(window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloatingSurfaceClip").Clip);
                var days = window.GetVisualDescendants().OfType<UniformGrid>().Single(g => g.Rows == 6);
                Assert.Equal(42, days.Children.Count);
                Assert.All(days.Children, d => Assert.True(d.Bounds.Width >= 24, $"window={window.Bounds}; grid={days.Bounds}; day={d.Bounds}"));
            }
        }
        finally { window.CloseForTransition(); }
    }
    [AvaloniaFact]
    public async Task UnifiedCalendar_ShowsAllSixWeeksWithoutScrollingMonth()
    {
        using var service = await Open(); using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single(); window.UpdateLayout(); await Task.Delay(50);
        var calendar = window.GetVisualDescendants().OfType<CalendarWidget>().Single();
        var month = calendar.GetVisualDescendants().OfType<UniformGrid>().Single(g => g.Rows == 6);
        var scroll = month.GetVisualAncestors().OfType<ScrollViewer>().First();
        var last = month.Children.Last(); var bottom = last.TranslatePoint(new Avalonia.Point(0, last.Bounds.Height), scroll);
        Assert.NotNull(bottom);
        Assert.True(bottom.Value.Y <= scroll.Bounds.Height, $"Month bottom={bottom.Value.Y}; viewport={scroll.Bounds.Height}");
    }
    [AvaloniaFact]
    public async Task BothModes_UseTheSameAxamlComponentSurfaces()
    {
        using var service=await Open(); using var presenter=new WorkspacePresenter(new(service,new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        foreach(var mode in new[]{DeskPilot.Core.Workspaces.WorkspaceMode.Unified,DeskPilot.Core.Workspaces.WorkspaceMode.Floating})
        {
            await presenter.SwitchModeAsync(mode);
            var surfaces=presenter.Windows.SelectMany(w=>w.GetVisualDescendants()).OfType<UserControl>().ToArray();
            foreach(var name in new[]{"SharedTaskSurface","SharedNotesSurface","SharedCalendarSurface","SharedDockSurface"})
                Assert.Single(surfaces,s=>s.Name==name);
        }
        await presenter.FlushAsync();
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}




