using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Desktop.ViewModels;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class VisualRefinementTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotVisualRefinement", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "visual.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync(); return service;
    }
    private static T Find<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Theory]
    [InlineData("Editor.lnk", FileSystemEntryKind.Shortcut, "Editor")]
    [InlineData("Editor.LNK", FileSystemEntryKind.File, "Editor")]
    [InlineData("Project.home.url", FileSystemEntryKind.Shortcut, "Project.home")]
    [InlineData("report.pdf", FileSystemEntryKind.File, "report.pdf")]
    [InlineData("notes.lnk", FileSystemEntryKind.Directory, "notes.lnk")]
    [InlineData(".lnk", FileSystemEntryKind.Shortcut, ".lnk")]
    public void FileCaptions_HideOnlyShortcutSuffixWithoutChangingIdentity(string name, FileSystemEntryKind kind, string expected)
    {
        var entry = FileEntry.Create(Path.Combine(_dir, name), kind); var path = entry.Path;
        Assert.Equal(expected, FileWorkspaceViewModel.DisplayName(entry));
        Assert.Equal(name, entry.Name); Assert.Equal(path, entry.Path);
    }

    [AvaloniaFact]
    public async Task ShortcutTile_UsesCleanCaptionAndKeepsOriginalPathAndContents()
    {
        using var service = await Open();
        var path = Path.Combine(_dir, "Test.app.LNK"); await File.WriteAllTextAsync(path, "shortcut fixture");
        var entry = FileEntry.Create(path, FileSystemEntryKind.Shortcut);
        var context = new UiContext(service, new FixtureCatalog(entry)); await context.Files.RefreshAsync();
        var members = service.State.Memberships;
        var widget = new FileWidget(context); var window = new Window { Content = widget, Width = 900, Height = 700 }; window.Show(); window.UpdateLayout();
        try
        {
            Assert.Contains(widget.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Test.app");
            Assert.DoesNotContain(widget.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Test.app.LNK");
            var tile = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("file"));
            Assert.Equal(path, ToolTip.GetTip(tile));
            Click(tile); Assert.Equal(members, service.State.Memberships);
            Assert.Equal("shortcut fixture", await File.ReadAllTextAsync(path));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task CategoryOverflow_KeepsEmptyAndSelectedCategoriesAccessible()
    {
        using var service = await Open();
        var entries = new List<FileEntry>();
        foreach (var name in new[] { "report.pdf", "photo.png", "bundle.zip", "setup.exe", "film.mp4", "code.cs" })
        {
            var path = Path.Combine(_dir, name); await File.WriteAllTextAsync(path, "fixture"); entries.Add(FileEntry.Create(path, FileSystemEntryKind.File));
        }
        var context = new UiContext(service, new FixtureCatalog(entries.ToArray())); await context.Files.RefreshAsync();
        var members = service.State.Memberships;
        var widget = new FileWidget(context); var window = new Window { Content = widget, Width = 520, Height = 440 }; window.Show(); window.UpdateLayout();
        try
        {
            var toolsToggle = Find<Avalonia.Controls.Primitives.ToggleButton>(widget, "CompactFileTools");
            toolsToggle.IsChecked = true; window.UpdateLayout();
            Find<ComboBox>(widget, "PresentationMode").SelectedIndex = 1;
            toolsToggle.IsChecked = false; window.UpdateLayout();
            var navigation = Find<StackPanel>(widget, "CategoryNavigation");
            var sidebar = Find<Border>(widget, "CategorySidebar");
            var rows = Find<Grid>(widget, "FileRowsArea");
            Assert.Equal(Avalonia.Layout.Orientation.Horizontal, navigation.Orientation);
            Assert.True(sidebar.IsEffectivelyVisible);
            foreach (var zone in service.State.Zones)
            {
                var key = navigation.Children.OfType<Button>().Single(b => Equals(b.Tag, zone.Id));
                Assert.Equal(zone.Name, AutomationProperties.GetName(key));
                Assert.True(DragDrop.GetAllowDrop(key), "Empty categories must remain visual drop targets.");
            }
            var categoryScroll = Find<ScrollViewer>(widget, "CategoryScroll");
            Assert.True(categoryScroll.Extent.Width > categoryScroll.Viewport.Width,
                $"All categories must remain independently scrollable: extent={categoryScroll.Extent.Width}, viewport={categoryScroll.Viewport.Width}.");
            Assert.True(categoryScroll.Extent.Height <= categoryScroll.Viewport.Height + 1,
                "Category navigation must stay in one horizontal row.");
            var sidebarTop = sidebar.TranslatePoint(default, widget)!.Value;
            var rowsTop = rows.TranslatePoint(default, widget)!.Value;
            Assert.True(rowsTop.Y >= sidebarTop.Y + sidebar.Bounds.Height,
                "Category navigation must remain above the aggregate file groups.");
            var emptyCategory = service.State.Zones.Single(z => z.Name == "工程设计");
            Click(navigation.Children.OfType<Button>().Single(b => Equals(b.Tag, emptyCategory.Id))); window.UpdateLayout();
            Assert.StartsWith("0 项", Find<TextBlock>(widget, "FileStatus").Text);
            Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, emptyCategory.Id) && b.Classes.Contains("active"));
            Assert.Equal(members, service.State.Memberships);
            Click(navigation.Children.OfType<Button>().Single(b => Equals(b.Tag, "all"))); window.UpdateLayout();
            Assert.StartsWith("6 项", Find<TextBlock>(widget, "FileStatus").Text); Assert.Equal(members, service.State.Memberships);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(280, 470)]
    [InlineData(760, 470)]
    public async Task CalendarNumbers_StayCenteredWithAndWithoutTaskMarkers(int width, int height)
    {
        using var service = await Open(); var now = DateTimeOffset.Now;
        await service.SaveTaskAsync(new("今天的任务", DueAt: now));
        var widget = new CalendarWidget(new(service, new FixtureCatalog()));
        var window = new Window { Content = widget, Width = width, Height = height }; window.Show(); window.UpdateLayout();
        try
        {
            var month = widget.GetVisualDescendants().OfType<UniformGrid>().Single(g => g.Rows == 6);
            Assert.Equal(42, month.Children.Count);
            foreach (var button in month.Children.OfType<Button>())
            {
                Assert.InRange(Math.Abs(button.Bounds.Width - 32), 0, 1);
                Assert.InRange(Math.Abs(button.Bounds.Height - 32), 0, 1);
                var index = month.Children.IndexOf(button);
                var cellCenter = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), month)!.Value;
                Assert.InRange(Math.Abs(cellCenter.X - (index % 7 + 0.5) * month.Bounds.Width / 7), 0, 1);
                Assert.InRange(Math.Abs(cellCenter.Y - (index / 7 + 0.5) * month.Bounds.Height / 6), 0, 1);
                var number = Find<TextBlock>(button, "DateNumber");
                var center = number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height / 2), button)!.Value;
                Assert.InRange(Math.Abs(center.X - button.Bounds.Width / 2), 0, 1);
                Assert.InRange(Math.Abs(center.Y - button.Bounds.Height / 2), 0, 1);
            }
            var selected = month.Children.OfType<Button>().Single(b => b.Classes.Contains("primary"));
            Assert.Equal(DateOnly.FromDateTime(now.LocalDateTime), widget.SelectedDate);
            Assert.True(Find<Ellipse>(selected, "TaskMarker").IsVisible);
            Assert.Equal(now.Day.ToString(), Find<TextBlock>(selected, "DateNumber").Text);
            Assert.NotNull(AutomationProperties.GetName(selected));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(280, 336)]
    [InlineData(760, 346)]
    public async Task EmptyMonth_FitsSixWeeksWithoutRedundantAgendaOrScrolling(int width, int height)
    {
        using var service = await Open();
        Assert.Empty(service.State.Tasks);
        var widget = new CalendarWidget(new(service, new FixtureCatalog()));
        var window = new Window { Content = widget, Width = width, Height = height };
        window.Show(); window.UpdateLayout();
        try
        {
            var body = Find<StackPanel>(widget, "CalendarBody");
            var month = body.Children.OfType<UniformGrid>().Single(g => g.Rows == 6);
            var scroll = body.GetVisualAncestors().OfType<ScrollViewer>().First();
            Assert.Equal(42, month.Children.Count);
            Assert.Equal(2, body.Children.OfType<UniformGrid>().Count());
            Assert.DoesNotContain(body.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "暂无已安排任务");
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 1,
                $"Empty month must fit without redundant agenda height: extent={scroll.Extent}; viewport={scroll.Viewport}");
            var lastBottom = month.Children.Last().TranslatePoint(new Point(0, month.Children.Last().Bounds.Height), scroll)!.Value.Y;
            Assert.True(lastBottom <= scroll.Viewport.Height + 1,
                $"Sixth week must remain visible: bottom={lastBottom}; viewport={scroll.Viewport}");
            var selected = month.Children.OfType<Button>().Single(b => b.Classes.Contains("primary"));
            Assert.InRange(Math.Abs(selected.Bounds.Width - 32), 0, 1);
            Assert.InRange(Math.Abs(selected.Bounds.Height - 32), 0, 1);
            Assert.False(Find<Ellipse>(selected, "TaskMarker").IsVisible);
            var number = Find<TextBlock>(selected, "DateNumber");
            var center = number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height / 2), selected)!.Value;
            Assert.InRange(Math.Abs(center.X - selected.Bounds.Width / 2), 0, 1);
            Assert.InRange(Math.Abs(center.Y - selected.Bounds.Height / 2), 0, 1);
            scroll.Offset = new Vector(0, scroll.Extent.Height); window.UpdateLayout();
            Assert.InRange(scroll.Offset.Y, 0, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task FloatingCommands_KeepAccessibleStateAndDoNotMoveOnButtonClick()
    {
        using var service = await Open(); var context = new UiContext(service, new FixtureCatalog());
        var profile = service.State.ActiveProfile; var state = profile.Widgets.First(w => w.Kind == WidgetKind.FileBrowser) with { IsLocked = false, Layer = WindowLayer.Normal };
        await service.SaveWidgetAsync(profile.Id, state);
        var window = new WidgetWindow(context, profile.Id, state); window.Show(); window.UpdateLayout();
        try
        {
            var before = window.Position;
            foreach (var name in new[] { "WidgetCollapse", "WidgetMore" })
            {
                var button = Find<Button>(window, name);
                Assert.IsType<PathIcon>(button.Content); Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)));
            }
            var more = Find<Button>(window, "WidgetMore");
            Click(more); await Task.Delay(20);
            var menu = Assert.IsType<ContextMenu>(more.ContextMenu); Assert.True(menu.IsOpen);
            foreach (var name in new[] { "WidgetLock", "WidgetMinimize", "WidgetSettings", "WidgetHide" })
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(menu.Items.OfType<MenuItem>().Single(item => item.Name == name))));
            var lockAction = menu.Items.OfType<MenuItem>().Single(item => item.Name == "WidgetLock");
            lockAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.Close();
            for (var i = 0; i < 100 && !service.State.ActiveProfile.Widgets.Single(w => w.Id == state.Id).IsLocked; i++) await Task.Delay(5);
            var locked = service.State.ActiveProfile.Widgets.Single(w => w.Id == state.Id); Assert.True(locked.IsLocked); window.Apply(locked);
            Assert.Equal("解锁位置和尺寸", AutomationProperties.GetName(lockAction));            Assert.Equal(before, window.Position);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("widgetHeading") && t.IsEffectivelyVisible);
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
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
