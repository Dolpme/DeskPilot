using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class UnifiedLayoutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotUnifiedLayout", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "layout.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync(); return service;
    }
    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaTheory]
    [InlineData(1900, 1100)]
    [InlineData(1340, 900)]
    [InlineData(1100, 760)]
    [InlineData(860, 620)]
    public async Task Resize_KeepsFilesBesideSupportAndDockInsideWindow(int width, int height)
    {
        using var service = await Open(); using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single();
        window.Width = width; window.Height = height;
        await Task.Delay(80); window.UpdateLayout();
        var files = Find<Border>(window, "FilesPanel");
        var support = Find<ScrollViewer>(window, "WorkspaceSupportScroll");
        var dock = Find<Border>(window, "DockPanel");
        var fileTop = files.TranslatePoint(default, window)!.Value;
        var supportTop = support.TranslatePoint(default, window)!.Value;
        var dockTop = dock.TranslatePoint(default, window)!.Value;
        var body = Find<Grid>(window, "WorkspaceBody");
        Assert.InRange(body.Bounds.Width, 1, 1600);
        Assert.InRange(body.Bounds.Height, 240, height - 100);
        Assert.True(files.Bounds.Width >= support.Bounds.Width,
            $"The aggregate workspace must be the primary content area: files={files.Bounds}; support={support.Bounds}");
        Assert.True(fileTop.X + files.Bounds.Width <= width, "File workspace must fit inside the window.");
        Assert.InRange(Math.Abs(fileTop.Y - supportTop.Y), 0, 1);
        Assert.True(fileTop.X >= supportTop.X + support.Bounds.Width, "Files must stay beside the auxiliary column.");
        Assert.True(fileTop.Y + files.Bounds.Height <= dockTop.Y, $"files={files.Bounds}; dock={dockTop}");
        Assert.True(dockTop.Y + dock.Bounds.Height < height, $"Dock extends below {height}.");
        Assert.True(files.Bounds.Height >= 240);
        var grip = Find<Border>(window, "WorkspaceResizeGrip");
        Assert.True(grip.IsEffectivelyVisible);
        Assert.True(grip.Bounds.Width >= 28 && grip.Bounds.Height >= 28);
        var calendar = Find<Border>(window, "CalendarPanel");
        var tasks = Find<Border>(window, "TasksPanel");
        var notes = Find<Border>(window, "NotesPanel");
        var calendarTop = calendar.TranslatePoint(default, support)!.Value;
        var taskTop = tasks.TranslatePoint(default, support)!.Value;
        var noteTop = notes.TranslatePoint(default, support)!.Value;
        Assert.True(noteTop.Y >= taskTop.Y + tasks.Bounds.Height, "Notes follow tasks in the shared support column.");
        var capture = Find<ScrollViewer>(window, "WorkspaceCaptureScroll");
        var captureBottom = capture.TranslatePoint(new Point(0, capture.Bounds.Height), support)!.Value.Y;
        Assert.True(calendarTop.Y >= captureBottom, "Calendar follows the task and notes capture region in both themes.");
        Assert.InRange(Math.Abs(tasks.Bounds.Width - notes.Bounds.Width), 0, 1);
        Assert.InRange(Math.Abs(tasks.Bounds.Width - calendar.Bounds.Width), 0, 1);        Assert.InRange(Math.Abs(dockTop.X + dock.Bounds.Width / 2 - width / 2), 0, 2);
        Assert.InRange(dock.Bounds.Width, 200, Math.Min(1600, width - 40));
        var month = Find<Border>(window, "CalendarPanel").GetVisualDescendants().OfType<UniformGrid>().Single(g => g.Rows == 6);
        Assert.All(month.Children, day => Assert.True(day.Bounds.Width >= 24, $"day={day.Bounds}; width={width}"));
        var monthScroll = month.GetVisualAncestors().OfType<ScrollViewer>().First();
        var last = month.Children.Last().TranslatePoint(new Point(0, month.Children.Last().Bounds.Height), monthScroll)!.Value;
        Assert.True(last.Y <= monthScroll.Bounds.Height + 1, $"Sixth week bottom={last.Y}; viewport={monthScroll.Bounds.Height}");
    }

    [AvaloniaTheory]
    [InlineData(1340, 900)]
    [InlineData(1900, 1100)]
    public async Task DefaultAndWideWorkspace_KeepSupportCardsReadableAndReachable(int width, int height)
    {
        using var service = await Open();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single();
        window.Width = width; window.Height = height;
        await Task.Delay(80); window.UpdateLayout();
        var support = Find<ScrollViewer>(window, "WorkspaceSupportScroll");
        Assert.True(support.Viewport.Height >= 622, $"Support viewport must use the available default window height: {support.Viewport}");
        Assert.InRange(support.Offset.Y, 0, 1);
        foreach (var name in new[] { "TasksPanel", "NotesPanel", "CalendarPanel" })
        {
            var card = Find<Border>(window, name);
            var viewport = name == "CalendarPanel" ? support : Find<ScrollViewer>(window, "WorkspaceCaptureScroll");
            viewport.Offset = new Vector(0, name == "CalendarPanel" ? 0 : card.Bounds.Y); window.UpdateLayout();
            var top = card.TranslatePoint(default, viewport)!.Value.Y;
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), viewport)!.Value.Y;
            Assert.True(top >= -1 && bottom <= viewport.Viewport.Height + 1,
                $"{name} must be fully reachable through its scroll region: top={top}; bottom={bottom}; viewport={viewport.Viewport}");
            Assert.True(card.Bounds.Height >= (name == "CalendarPanel" ? 380 : name == "TasksPanel" ? 230 : 190),
                $"{name} must retain usable content height: {card.Bounds}");        }
    }

    [AvaloniaFact]
    public async Task HidingCalendar_ReclaimsCardHeightWithoutRebuildingOrLosingTaskFocus()
    {
        using var service = await Open();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single();
        window.Width = 1340; window.Height = 900;
        await Task.Delay(80); window.UpdateLayout();
        var support = Find<ScrollViewer>(window, "WorkspaceSupportScroll");
        var calendar = Find<Border>(window, "CalendarPanel");
        var tasks = Find<Border>(window, "TasksPanel");
        var notes = Find<Border>(window, "NotesPanel");
        var taskContent = tasks.Child; var noteContent = notes.Child; var calendarContent = calendar.Child;
        var input = Find<TextBox>(tasks, "QuickTaskInput");
        Assert.True(input.Focus());
        var lowerHeight = tasks.Bounds.Height;
        var profile = service.State.ActiveProfile;
        var calendarState = profile.Widgets.Single(w => w.Kind == DeskPilot.Core.Workspaces.WidgetKind.Calendar);
        async Task SetCalendarVisible(bool visible)
        {
            await service.SaveWidgetAsync(profile.Id, calendarState with { IsVisible = visible });
            for (var i = 0; i < 100 && calendar.IsVisible != visible; i++)
            {
                await Task.Delay(10); window.UpdateLayout();
            }
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            Assert.Equal(visible, calendar.IsVisible);
        }
        await SetCalendarVisible(false);
        Assert.Same(window, presenter.Windows.Single());
        Assert.Same(taskContent, tasks.Child); Assert.Same(noteContent, notes.Child); Assert.Same(calendarContent, calendar.Child);
        Assert.True(input.IsFocused);
        Assert.True(tasks.Bounds.Height > lowerHeight, "Tasks must reclaim a share of the hidden calendar row.");
        Assert.InRange(Math.Abs(tasks.Bounds.Height + notes.Bounds.Height + 12 - support.Viewport.Height), 0, 1);
        Assert.True(support.Extent.Height <= support.Viewport.Height + 1);
        await SetCalendarVisible(true);
        Assert.Same(window, presenter.Windows.Single());
        Assert.Same(taskContent, tasks.Child); Assert.Same(noteContent, notes.Child); Assert.Same(calendarContent, calendar.Child);
        Assert.True(input.IsFocused);
        Assert.InRange(Math.Abs(tasks.Bounds.Height - lowerHeight), 0, 1);
        foreach (var card in new[] { calendar, tasks, notes })
        {
            var viewport = card == calendar ? support : Find<ScrollViewer>(window, "WorkspaceCaptureScroll");
            viewport.Offset = new Vector(0, card == calendar ? 0 : card.Bounds.Y); window.UpdateLayout();
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), viewport)!.Value.Y;
            Assert.True(bottom <= viewport.Viewport.Height + 1);
        }
    }

    [AvaloniaTheory]
    [InlineData(1340, 900)]
    [InlineData(1280, 768)]
    public async Task NormalHeight_KeepsCalendarVisibleWhileCaptureRegionScrolls(int width, int height)
    {
        using var service = await Open();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single(); window.Width = width; window.Height = height;
        await Task.Delay(80); window.UpdateLayout();
        var support = Find<ScrollViewer>(window, "WorkspaceSupportScroll");
        var capture = Find<ScrollViewer>(window, "WorkspaceCaptureScroll");
        var calendar = Find<Border>(window, "CalendarPanel");
        var files = Find<Border>(window, "FilesPanel");
        var tasks = Find<Border>(window, "TasksPanel");
        var notes = Find<Border>(window, "NotesPanel");
        var calendarContent = calendar.Child; var taskContent = tasks.Child; var noteContent = notes.Child;
        Assert.InRange(support.Offset.Y, 0, 1);
        Assert.True(support.Extent.Height <= support.Viewport.Height + 1);
        var calendarTop = calendar.TranslatePoint(default, support)!.Value;
        var calendarBottom = calendar.TranslatePoint(new Point(0, calendar.Bounds.Height), support)!.Value;
        Assert.True(calendarTop.Y >= 0 && calendarBottom.Y <= support.Viewport.Height + 1);
        Assert.True(calendar.Bounds.Height >= 380);
        var month = calendar.GetVisualDescendants().OfType<UniformGrid>().Single(g => g.Rows == 6);
        Assert.Equal(42, month.Children.Count);
        Assert.All(month.Children.OfType<Button>(), day => Assert.True(day.Bounds.Height >= 32));
        var monthViewport = month.GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True(month.Children.Last().TranslatePoint(new Point(0, month.Children.Last().Bounds.Height), monthViewport)!.Value.Y <= monthViewport.Viewport.Height + 1);
        var calendarPosition = calendar.TranslatePoint(default, window)!.Value;
        var filesPosition = files.TranslatePoint(default, window)!.Value;
        capture.Offset = new Vector(0, capture.Extent.Height); window.UpdateLayout();
        Assert.True(capture.Offset.Y > 0, "Task and note capture content remains independently scrollable.");
        Assert.Equal(calendarPosition, calendar.TranslatePoint(default, window)!.Value);
        Assert.Equal(filesPosition, files.TranslatePoint(default, window)!.Value);
        Assert.Same(calendarContent, calendar.Child); Assert.Same(taskContent, tasks.Child); Assert.Same(noteContent, notes.Child);
        capture.Offset = default; window.UpdateLayout();
        var input = Find<TextBox>(tasks, "QuickTaskInput"); input.Text = "尚未提交的输入";
        Assert.True(input.Focus());
        window.Height = height + 20; await Task.Delay(40); window.UpdateLayout();
        Assert.True(input.IsFocused); Assert.Equal("尚未提交的输入", input.Text);
        Assert.Same(taskContent, tasks.Child); Assert.Same(noteContent, notes.Child);
    }

    [AvaloniaFact]
    public async Task ShortWindow_CanScrollAuxiliaryPanelsWithoutScrollingFilesAway()
    {
        using var service = await Open(); using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single();
        window.Width = 860; window.Height = 620; await Task.Delay(80); window.UpdateLayout();
        var support = Find<ScrollViewer>(window, "WorkspaceSupportScroll"); var files = Find<Border>(window, "FilesPanel");
        var before = files.TranslatePoint(default, window)!.Value;
        Assert.True(support.Extent.Height > support.Viewport.Height);
        support.Offset = new Vector(0, Find<Border>(window, "NotesPanel").Bounds.Y); window.UpdateLayout();
        Assert.Equal(before, files.TranslatePoint(default, window)!.Value);
        var notes = Find<Border>(window, "NotesPanel");
        var noteTop = notes.TranslatePoint(default, support)!.Value;
        Assert.True(noteTop.Y < support.Viewport.Height && noteTop.Y + notes.Bounds.Height > 0, "Notes remain reachable.");
    }

    [AvaloniaFact]
    public async Task LongDock_RemainsBoundedAndScrollableAfterResize()
    {
        using var service = await Open();
        for (var i = 0; i < 30; i++) await service.SaveLauncherAsync(new(Guid.NewGuid(), "入口" + i, "https://example.com/" + i));
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single();
        foreach (var width in new[] { 1340, 860 })
        {
            window.Width = width; window.Height = 760; await Task.Delay(40); window.UpdateLayout();
            var dock = Find<Border>(window, "DockPanel");
            var scroll = dock.GetVisualDescendants().OfType<ScrollViewer>().Single();
            Assert.True(dock.Bounds.Width <= width - 40);
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
            scroll.Offset = new Vector(scroll.Extent.Width, 0); window.UpdateLayout();
            Assert.True(scroll.Offset.X > 0);
            var add = Find<Button>(dock, "DockAdd"); var point = add.TranslatePoint(default, window)!.Value;
            Assert.True(point.X + add.Bounds.Width <= width);
        }
    }

    [AvaloniaFact]
    public async Task DockChanges_ResizeExistingSurfaceWithoutLeavingEmptyShelf()
    {
        using var service = await Open();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single(); window.Width = 1340; window.Height = 900;
        await Task.Delay(40); window.UpdateLayout();
        var dock = Find<Border>(window, "DockPanel");
        var content = dock.Child;
        var emptyWidth = dock.Bounds.Width;
        Assert.InRange(emptyWidth, 200, window.Bounds.Width - 40);
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var id in ids) await service.SaveLauncherAsync(new(id, "测试入口", "https://example.com"));
        await Task.Delay(40); window.UpdateLayout();
        Assert.Same(content, dock.Child);
        Assert.InRange(Math.Abs(dock.Bounds.Width - emptyWidth), 0, 1);
        Assert.Equal(5, dock.GetVisualDescendants().Count(v => v.GetType().Name == "ShellImage"));
        var add = Find<Button>(dock, "DockAdd");
        var addRight = add.TranslatePoint(new Point(add.Bounds.Width, 0), dock)!.Value.X;
        Assert.True(add.IsEffectivelyVisible && addRight <= dock.Bounds.Width);
        foreach (var id in ids) await service.DeleteLauncherAsync(id);
        await Task.Delay(40); window.UpdateLayout();
        Assert.Same(content, dock.Child);
        Assert.InRange(Math.Abs(dock.Bounds.Width - emptyWidth), 0, 1);
    }

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
