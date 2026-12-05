using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class DesktopRefinementTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotRefinement", Guid.NewGuid().ToString("N"));
    private async Task<(WorkbenchService Service, UiContext Context, SqliteWorkbenchRepository Repository)> Open(params FileEntry[] entries)
    {
        var database = new SqliteDatabase(Path.Combine(_directory, "refinement.db"));
        await database.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(database);
        var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        await service.SetWidgetPlacementAsync(service.State.ActiveProfile.Id, WindowLayer.Normal, false);
        var context = new UiContext(service, new FixtureCatalog(entries)); await context.Files.RefreshAsync();
        return (service, context, repository);
    }
    private static T Find<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static MenuItem Action(WidgetWindow window, string name) => Find<Button>(window, "WidgetMore").ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Name == name);
    private static void Invoke(WidgetWindow window, string name)
    {
        var more = Find<Button>(window, "WidgetMore"); Click(more);
        Assert.True(more.ContextMenu!.IsOpen);
        Action(window, name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); more.ContextMenu.Close();
    }
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
    private static WidgetWindow Widget(WorkspacePresenter presenter, WorkbenchService service, WidgetKind kind)
    {
        var id = service.State.ActiveProfile.Widgets.Single(w => w.Kind == kind).Id;
        return presenter.Windows.OfType<WidgetWindow>().Single(w => w.WidgetId == id);
    }
    private static void AssertGeometry(WidgetState expected, WidgetState actual)
    {
        Assert.Equal(expected.X, actual.X); Assert.Equal(expected.Y, actual.Y);
        Assert.Equal(expected.Width, actual.Width); Assert.Equal(expected.Height, actual.Height);
    }

    [AvaloniaFact]
    public async Task QuietRestore_DoesNotOpenManager_AndAllHiddenWidgetsCanBeRecovered()
    {
        var opened = await Open(); using var service = opened.Service; using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        Assert.Equal(5, presenter.Windows.OfType<WidgetWindow>().Count());
        Assert.DoesNotContain(presenter.Windows, w => w.Name == "FloatingController");
        presenter.ShowWorkspace(); Assert.DoesNotContain(presenter.Windows, w => w.Name == "FloatingController");
        var profile = service.State.ActiveProfile; var ids = profile.Widgets.Select(w => w.Id).ToArray();
        await service.SaveProfileAsync(profile with { Widgets = profile.Widgets.Select(w => w with { IsVisible = false }).ToArray() });
        await Until(() => !presenter.Windows.OfType<WidgetWindow>().Any());
        await opened.Context.ManageDesktop!();
        var manager = presenter.Windows.Single(w => w.Name == "FloatingController");
        Assert.Contains(manager.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("均已隐藏") == true);
        manager.GetVisualDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, "待办事项")).IsChecked = true;
        await Until(() => presenter.Windows.OfType<WidgetWindow>().Count() == 1);
        Assert.Equal(WidgetKind.Todo, service.State.ActiveProfile.Widgets.Single(w => w.IsVisible).Kind);
        Assert.Equal(ids, service.State.ActiveProfile.Widgets.Select(w => w.Id).ToArray());
        await presenter.FlushAsync();
    }

    [AvaloniaFact]
    public async Task MoreMenu_OpensFromKeyboardAndPreservesLockMinimizeHideActions()
    {
        var opened = await Open(); using var service = opened.Service; using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var window = Widget(presenter, service, WidgetKind.FileBrowser); window.UpdateLayout();
        var header = Find<Grid>(window, "WidgetHeader");
        Assert.Equal(new[] { "WidgetLockToggle", "WidgetCollapse", "WidgetMore", "WidgetHideButton" }, header.GetVisualDescendants().OfType<Button>().Select(b => b.Name).ToArray());
        var more = Find<Button>(window, "WidgetMore"); Assert.True(more.Focus());
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "Enter");
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "Enter");
        await Until(() => more.ContextMenu!.IsOpen);
        foreach (var item in more.ContextMenu!.Items.OfType<MenuItem>())
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(item)));
        Assert.NotNull(Action(window, "WidgetManageDesktop")); Assert.NotNull(Action(window, "WidgetUnified"));
        more.ContextMenu.Close();
        var before = window.Position; Invoke(window, "WidgetLock");
        await Until(() => service.State.ActiveProfile.Widgets.Single(w => w.Id == window.WidgetId).IsLocked && !window.CanResize);
        Assert.Equal(before, window.Position);
        Assert.Equal("解锁位置和尺寸", AutomationProperties.GetName(Action(window, "WidgetLock")));
        Invoke(window, "WidgetMinimize"); await Until(() => window.WindowState == WindowState.Minimized);
        window.Restore(); Assert.Equal(WindowState.Normal, window.WindowState);
        Invoke(window, "WidgetHide"); await Until(() => !presenter.Windows.Contains(window));
        Assert.False(service.State.ActiveProfile.Widgets.Single(w => w.Id == window.WidgetId).IsVisible);
        await presenter.FlushAsync();
    }

    [AvaloniaFact]
    public async Task MinimizedIconicCoordinates_AreNotPersistedByManagerOrModeSwitch()
    {
        var opened = await Open(); using var service = opened.Service; using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var window = Widget(presenter, service, WidgetKind.Notes);
        window.Position = new PixelPoint(120, 140); window.Width = 420; window.Height = 400;
        await presenter.FlushAsync();
        var normal = (await opened.Repository.LoadAsync()).Document.Profiles.Single(p => p.Id == service.State.ActiveProfile.Id).Widgets.Single(w => w.Id == window.WidgetId);
        Invoke(window, "WidgetMinimize"); await Until(() => window.WindowState == WindowState.Minimized);
        // Headless models Win32 iconic coordinates; this is not a native Windows minimization claim.
        window.Position = new PixelPoint(-32000, -32000);
        await presenter.FlushAsync();
        AssertGeometry(normal, (await opened.Repository.LoadAsync()).Document.Profiles.Single(p => p.Id == service.State.ActiveProfile.Id).Widgets.Single(w => w.Id == window.WidgetId));
        await presenter.OpenDesktopManagerAsync(); Assert.Equal(WindowState.Normal, window.WindowState);
        Assert.Equal(new PixelPoint((int)normal.X, (int)normal.Y), window.Position);
        await presenter.FlushAsync();
        await presenter.SwitchModeAsync(WorkspaceMode.Unified);
        AssertGeometry(normal, (await opened.Repository.LoadAsync()).Document.Profiles.Single(p => p.Id == service.State.ActiveProfile.Id).Widgets.Single(w => w.Id == window.WidgetId));
    }

    [AvaloniaFact]
    public async Task CollapseNotes_FlushesEditsPreservesEditorAndKeepsErrorsVisible()
    {
        var opened = await Open(); using var service = opened.Service;
        await service.SaveNoteAsync(new(Guid.NewGuid(), "原标题", "原正文", "sand", DateTimeOffset.UtcNow));
        using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var window = Widget(presenter, service, WidgetKind.Notes);
        var notes = window.GetVisualDescendants().OfType<NotesWidget>().Single();
        var editor = Find<TextBox>(window, "NoteTextInput"); editor.Text = "折叠前最新正文";
        Find<TextBox>(window, "NoteTitleInput").Text = "折叠前新标题";
        Click(Find<Button>(window, "WidgetCollapse"));
        await Until(() => service.State.ActiveProfile.Widgets.Single(w => w.Id == window.WidgetId).IsCollapsed);
        window.UpdateLayout();
        Assert.Same(notes, window.GetVisualDescendants().OfType<NotesWidget>().Single());
        Assert.Same(editor, Find<TextBox>(window, "NoteTextInput"));
        var persisted = Assert.Single((await opened.Repository.LoadAsync()).Document.Notes);
        Assert.Equal("折叠前最新正文", persisted.Text); Assert.Equal("折叠前新标题", persisted.Title);
        var summary = Find<TextBlock>(window, "WidgetSummary");
        Assert.True(summary.IsEffectivelyVisible); Assert.Contains("1 张便签", summary.Text); Assert.Contains("折叠前新标题", summary.Text);
        Assert.Equal(72, window.Height);
        // Injected presentation status checks layout only, not an actual disk failure.
        window.SetStatus("保存失败（呈现状态测试）");
        output.WriteLine($"Immediately after SetStatus: Height={window.Height}; ClientSize={window.ClientSize}; Bounds={window.Bounds}");
        await Until(() => window.Bounds.Height == 100); window.UpdateLayout();
        var status = Find<TextBlock>(window, "WidgetStatus"); Assert.True(status.IsEffectivelyVisible);
        Assert.True(summary.IsEffectivelyVisible); Assert.Equal(100, window.Height);
        var bottom = status.TranslatePoint(new Point(0, status.Bounds.Height), window);
        Assert.NotNull(bottom); Assert.True(bottom.Value.Y <= window.Bounds.Height, $"status={status.Bounds}; bottom={bottom}; window={window.Bounds}; summary={summary.Bounds}");
        output.WriteLine($"Settled: Height={window.Height}; ClientSize={window.ClientSize}; Bounds={window.Bounds}; Status={status.Bounds}; Bottom={bottom}; Summary={summary.Bounds}");
        Click(Find<Button>(window, "WidgetCollapse"));
        await Until(() => !service.State.ActiveProfile.Widgets.Single(w => w.Id == window.WidgetId).IsCollapsed);
        Assert.Same(editor, Find<TextBox>(window, "NoteTextInput")); Assert.Equal("折叠前最新正文", editor.Text);
        await presenter.FlushAsync();
    }

    [AvaloniaFact]
    public async Task Summaries_FollowActualFilters_AndNoteChangesDoNotRebuildFiles()
    {
        Directory.CreateDirectory(_directory);
        var report = Path.Combine(_directory, "report.pdf"); var photo = Path.Combine(_directory, "photo.png");
        await File.WriteAllTextAsync(report, "fixture"); await File.WriteAllTextAsync(photo, "fixture");
        var opened = await Open(FileEntry.Create(report, FileSystemEntryKind.File), FileEntry.Create(photo, FileSystemEntryKind.File));
        using var service = opened.Service;
        await service.SaveTaskAsync(new("今日任务", DueAt: DateTimeOffset.Now));
        await service.SaveTaskAsync(new("收件箱任务"));
        using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var filesWindow = Widget(presenter, service, WidgetKind.FileBrowser);
        var files = filesWindow.GetVisualDescendants().OfType<FileWidget>().Single();
        Find<TextBox>(filesWindow, "FileSearch").Text = "report";
        await Until(() => files.CollapsedSummary.Contains("1 项"));
        var tasksWindow = Widget(presenter, service, WidgetKind.Todo);
        var tasks = tasksWindow.GetVisualDescendants().OfType<TaskWidget>().Single();
        var taskView = Find<ComboBox>(tasksWindow, "TaskView");
        taskView.SelectedItem = taskView.Items.Cast<object>().Single(item => item.ToString() == "今日");
        await Until(() => tasks.CollapsedSummary.Contains("今日") && tasks.CollapsedSummary.Contains("1 项"));
        Click(Find<Button>(filesWindow, "WidgetCollapse"));
        await Until(() => Find<TextBlock>(filesWindow, "WidgetSummary").IsEffectivelyVisible);
        Assert.Equal(files.CollapsedSummary, Find<TextBlock>(filesWindow, "WidgetSummary").Text);
        var renderCount = files.RenderCount;
        await service.SaveNoteAsync(new(Guid.NewGuid(), "不应重建文件", "独立模块更新", "sand", DateTimeOffset.UtcNow));
        await Task.Delay(60);
        Assert.Equal(renderCount, files.RenderCount);
        Assert.Same(files, filesWindow.GetVisualDescendants().OfType<FileWidget>().Single());
        Assert.Equal(files.CollapsedSummary, Find<TextBlock>(filesWindow, "WidgetSummary").Text);
        await presenter.FlushAsync();
    }

    [AvaloniaFact]
    public async Task CalendarSummary_TracksSelectedDateAndTaskChangesWhileCollapsed()
    {
        var opened = await Open(); using var service = opened.Service; using var presenter = new WorkspacePresenter(opened.Context);
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var window = Widget(presenter, service, WidgetKind.Calendar);
        var calendar = window.GetVisualDescendants().OfType<CalendarWidget>().Single();
        Click(Find<Button>(window, "NextPeriod")); Click(Find<Button>(window, "WidgetCollapse"));
        await Until(() => Find<TextBlock>(window, "WidgetSummary").IsEffectivelyVisible);
        Assert.Contains(calendar.SelectedDate.ToString("M月d日"), Find<TextBlock>(window, "WidgetSummary").Text);
        var date = calendar.SelectedDate.ToDateTime(new TimeOnly(12, 0));
        await service.SaveTaskAsync(new("选中日任务", DueAt: new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date))));
        await Until(() => Find<TextBlock>(window, "WidgetSummary").Text?.Contains("1 项待办") == true);
        Assert.Same(calendar, window.GetVisualDescendants().OfType<CalendarWidget>().Single()); await presenter.FlushAsync();
    }

    [AvaloniaTheory]
    [InlineData(104, 0)]
    [InlineData(104, 8)]
    [InlineData(120, 8)]
    public async Task CompactDock_KeepsAddAndLaunchersInsideVerticalViewport(double height, int count)
    {
        var opened = await Open(); using var service = opened.Service;
        for (var i = 0; i < count; i++) await service.SaveLauncherAsync(new(Guid.NewGuid(), "入口" + i, "https://example.com/" + i));
        var state = service.State.ActiveProfile.Widgets.Single(w => w.Kind == WidgetKind.AppDock) with { Width = 400, Height = height, Layer = WindowLayer.Normal };
        var window = new WidgetWindow(opened.Context, service.State.ActiveProfile.Id, state); window.Show(); window.UpdateLayout();
        try
        {
            await Task.Delay(30); window.UpdateLayout(); Assert.Equal(height, window.Height);
            var add = Find<Button>(window, "DockAdd"); Assert.True(add.IsEffectivelyVisible);
            Assert.True(add.Bounds.Width >= 32 && add.Bounds.Height >= 32);
            var bottom = add.TranslatePoint(new Point(0, add.Bounds.Height), window);
            Assert.NotNull(bottom); Assert.True(bottom.Value.Y <= window.Bounds.Height);
            var scroll = Find<ScrollViewer>(window, "DockScroll");
            Assert.False(Find<TextBlock>(window, "WidgetStatus").IsVisible); // Normal, healthy Dock; no status row is part of this acceptance case.
            output.WriteLine($"Dock: Height={window.Height}; ClientSize={window.ClientSize}; Bounds={window.Bounds}; Count={count}; Viewport={scroll.Viewport}; Extent={scroll.Extent}");
            Assert.Equal(ScrollBarVisibility.Auto, scroll.HorizontalScrollBarVisibility); Assert.Equal(ScrollBarVisibility.Disabled, scroll.VerticalScrollBarVisibility);
            if (count > 0)
            {
                Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
                var first = scroll.GetVisualDescendants().OfType<Button>().First();
                Assert.Equal("入口0", AutomationProperties.GetName(first));
                var top = first.TranslatePoint(default, scroll);
                var end = first.TranslatePoint(new Point(0, first.Bounds.Height), scroll);
                Assert.NotNull(top); Assert.NotNull(end);
                Assert.True(top.Value.Y >= 0 && end.Value.Y <= scroll.Viewport.Height,
                    $"height={height}; button={first.Bounds}; top={top}; bottom={end}; viewport={scroll.Viewport}");
            }
            else Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "添加常用软件、文件或网址。" && t.IsEffectivelyVisible);
            await window.FlushAsync();
        }
        finally { window.CloseForTransition(); }
    }

    [AvaloniaFact]
    public async Task CompactDock_WithPlacementFallback_KeepsStatusAndLaunchersUnclipped()
    {
        var opened = await Open(); using var service = opened.Service;
        for (var i = 0; i < 8; i++) await service.SaveLauncherAsync(new(Guid.NewGuid(), "入口" + i, "https://example.com/" + i));
        var state = service.State.ActiveProfile.Widgets.Single(w => w.Kind == WidgetKind.AppDock) with { Width = 400, Height = 104, Layer = WindowLayer.Normal };
        var window = new WidgetWindow(opened.Context, service.State.ActiveProfile.Id, state); window.Show();
        try
        {
            await Until(() => window.Bounds.Height == 104);
            // Presentation injection models an actual attachment fallback message, not a native embedding claim.
            window.SetStatus("桌面附着暂不可用，已降级为普通悬浮；请从管理自由桌面重试固定。");
            await Until(() => window.Bounds.Height >= window.MinHeight && window.ClientSize.Height == window.Bounds.Height); window.UpdateLayout();
            var status = Find<TextBlock>(window, "WidgetStatus"); Assert.True(status.IsEffectivelyVisible);
            var scroll = Find<ScrollViewer>(window, "DockScroll");
            var first = scroll.GetVisualDescendants().OfType<Button>().First();
            var top = first.TranslatePoint(default, scroll);
            var bottom = first.TranslatePoint(new Point(0, first.Bounds.Height), scroll);
            var statusBottom = status.TranslatePoint(new Point(0, status.Bounds.Height), window);
            var scrollBottom = scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), window);
            output.WriteLine($"Fallback Dock: Height={window.Height}; MinHeight={window.MinHeight}; ClientSize={window.ClientSize}; Bounds={window.Bounds}; Status={status.Bounds}; StatusBottom={statusBottom}; Scroll={scroll.Bounds}; ScrollBottom={scrollBottom}; Viewport={scroll.Viewport}; LauncherTop={top}; LauncherBottom={bottom}");
            Assert.NotNull(statusBottom);
            Assert.True(statusBottom.Value.Y <= window.Bounds.Height, $"Status bottom={statusBottom}; window={window.Bounds}");
            Assert.NotNull(scrollBottom);
            Assert.True(scrollBottom.Value.Y <= window.Bounds.Height, $"Dock viewport bottom={scrollBottom}; window={window.Bounds}");
            Assert.NotNull(top); Assert.NotNull(bottom);
            Assert.True(top.Value.Y >= 0 && bottom.Value.Y <= scroll.Viewport.Height, $"Launcher={first.Bounds}; top={top}; bottom={bottom}; viewport={scroll.Viewport}");
            var statusTop = status.TranslatePoint(default, window)!.Value.Y;
            foreach (var content in first.GetVisualDescendants().OfType<Control>().Where(c => c is TextBlock || c.GetType().Name == "ShellImage"))
            {
                var contentTop = content.TranslatePoint(default, scroll)!.Value.Y;
                var contentBottom = content.TranslatePoint(new Point(0, content.Bounds.Height), scroll)!.Value.Y;
                var contentWindowBottom = content.TranslatePoint(new Point(0, content.Bounds.Height), window)!.Value.Y;
                output.WriteLine($"Launcher content: {content.GetType().Name}; Bounds={content.Bounds}; Top={contentTop}; Bottom={contentBottom}; WindowBottom={contentWindowBottom}; StatusTop={statusTop}");
                Assert.True(contentTop >= 0 && contentBottom <= scroll.Viewport.Height, $"Clipped {content.GetType().Name}: {contentTop}..{contentBottom}; viewport={scroll.Viewport}");
                Assert.True(contentWindowBottom <= statusTop, $"Overlapping {content.GetType().Name}: bottom={contentWindowBottom}; statusTop={statusTop}");
            }
            await window.FlushAsync();
        }
        finally { window.CloseForTransition(); }
    }

    private sealed class FixtureCatalog(params FileEntry[] entries) : IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogResult(entries, []));
        public FileEntry Inspect(string path) => entries.Single(e => e.Path == NormalizedPath.From(path));
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
