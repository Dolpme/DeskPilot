using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

public sealed class ExperienceRefinementTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotExperience", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "experience.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync(); return service;
    }
    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    [AvaloniaFact]
    public async Task FileNavigation_AdaptsWithoutResettingExpandedTools()
    {
        using var service = await Open(); var widget = new FileWidget(new(service, new FixtureCatalog()));
        var window = new Window { Content = widget, Width = 900, Height = 700 }; window.Show(); window.UpdateLayout();
        try
        {
            var tools = Find<Expander>(widget, "FileTools");
            var navigation = Find<StackPanel>(widget, "CategoryNavigation");
            var sidebar = Find<Border>(widget, "CategorySidebar");
            Assert.False(tools.IsExpanded); Assert.True(sidebar.IsEffectivelyVisible);
            Assert.Equal(Avalonia.Layout.Orientation.Horizontal, navigation.Orientation);
            foreach (var zone in service.State.Zones)
                Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, zone.Id));
            Find<Avalonia.Controls.Primitives.ToggleButton>(widget, "CompactFileTools").IsChecked = true; window.UpdateLayout();
            Find<ComboBox>(widget, "PresentationMode").SelectedIndex = 1; window.UpdateLayout();
            Assert.True(navigation.IsEffectivelyVisible);
            tools.IsExpanded = true; window.Width = 440; window.Height = 440;
            await Until(() => { window.UpdateLayout(); return widget.Bounds.Width < 560; });
            Assert.True(sidebar.IsEffectivelyVisible); Assert.True(navigation.IsEffectivelyVisible); Assert.True(tools.IsExpanded);
            foreach (var zone in service.State.Zones)
                Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, zone.Id));
            window.Width = 900; window.Height = 700;
            await Until(() => { window.UpdateLayout(); return widget.Bounds.Width >= 560; });
            Assert.True(tools.IsExpanded); Assert.True(navigation.IsEffectivelyVisible); await widget.FlushAsync();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ClearFileFilters_RestoresResultsAndPersistsWithoutChangingMembership()
    {
        using var service = await Open(); Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "document.pdf"); await File.WriteAllTextAsync(path, "fixture");
        var zone = service.State.Zones.Single(z => z.Name == "文档").Id;
        await service.AssignFilesAsync([path], zone); await service.SetFileLabelsAsync(path, ["work"]);
        var context = new UiContext(service, new FixtureCatalog(FileEntry.Create(path, FileSystemEntryKind.File))); await context.Files.RefreshAsync();
        var widget = new FileWidget(context); var window = new Window { Content = widget, Width = 900, Height = 700 }; window.Show();
        var memberships = service.State.Memberships;
        try
        {
            Click(Find<StackPanel>(widget, "CategoryNavigation").Children.OfType<Button>().Single(b => Equals(b.Tag, zone)));
            Find<Expander>(widget, "FileTools").IsExpanded = true; window.UpdateLayout();
            var filters = Find<WrapPanel>(widget, "FileFilters").Children.OfType<ComboBox>().ToArray();
            filters.Single(c => c.Items.Cast<object>().Any(i => Equals(i, "全部类型"))).SelectedItem = "图像";
            filters.Single(c => c.Items.Cast<object>().Any(i => Equals(i, "work"))).SelectedItem = "work";
            Find<TextBox>(widget, "FileSearch").Text = "no match";
            await Until(() => Find<TextBlock>(widget, "FileStatus").Text!.StartsWith("0 项"));
            Find<Expander>(widget, "FileTools").IsExpanded = false; window.UpdateLayout();
            var clear = Find<Button>(widget, "FileClearFilters"); Assert.True(clear.IsEffectivelyVisible); Click(clear);
            await Until(() => Find<TextBlock>(widget, "FileStatus").Text!.StartsWith("1 项")); await widget.FlushAsync();
            Assert.False(clear.IsVisible); Assert.Equal(memberships, service.State.Memberships);
        }
        finally { window.Close(); }
        using var reopened = await Open(); var saved = reopened.State.ActiveProfile.FileView!;
        Assert.Equal(zone, saved.SelectedZoneId); Assert.Equal("", saved.Search); Assert.Equal("全部类型", saved.Type); Assert.Null(saved.Tag);
        Assert.Equal("fixture", await File.ReadAllTextAsync(path));
    }

    [AvaloniaFact]
    public async Task UnassignedView_RestoresAfterRecreation()
    {
        using var service = await Open();
        await service.SaveSettingsAsync(service.State.ActiveProfile, false, true, true, false, "Ctrl+Alt+Space", autoClassify: false);
        Directory.CreateDirectory(_dir); var path = Path.Combine(_dir, "unassigned.fixture"); await File.WriteAllTextAsync(path, "fixture");
        var entry = FileEntry.Create(path, FileSystemEntryKind.File);
        var context = new UiContext(service, new FixtureCatalog(entry)); await context.Files.RefreshAsync();
        var widget = new FileWidget(context); var window = new Window { Content = widget, Width = 900, Height = 700 }; window.Show();
        var memberships = service.State.Memberships;
        try
        {
            Click(Find<StackPanel>(widget, "CategoryNavigation").Children.OfType<Button>().Single(b => Equals(b.Tag, "unassigned")));
            await widget.FlushAsync();
            Assert.True(service.State.ActiveProfile.FileView!.UnassignedOnly); Assert.Equal(memberships, service.State.Memberships);
        }
        finally { window.Close(); }
        using var reopened = await Open(); var secondContext = new UiContext(reopened, new FixtureCatalog(entry)); await secondContext.Files.RefreshAsync();
        var replacement = new FileWidget(secondContext); var second = new Window { Content = replacement, Width = 900, Height = 700 }; second.Show();
        try
        {
            Assert.True(reopened.State.ActiveProfile.FileView!.UnassignedOnly);
            Assert.Contains(Find<StackPanel>(replacement, "CategoryNavigation").Children.OfType<Button>(),
                b => Equals(b.Tag, "unassigned") && b.Classes.Contains("active"));
            Assert.StartsWith("1 项", Find<TextBlock>(replacement, "FileStatus").Text);
            Assert.Equal(memberships, reopened.State.Memberships);
        }
        finally { second.Close(); }
    }

    [AvaloniaFact]
    public async Task QuickTaskDestination_MatchesPersistedInboxTodayAndCustomList()
    {
        using var service = await Open(); var list = new TaskList(Guid.NewGuid(), "个人清单"); await service.SaveListAsync(list);
        var widget = new TaskWidget(new(service, new FixtureCatalog())); var window = new Window { Content = widget, Width = 520, Height = 400 }; window.Show();
        try
        {
            var view = Find<ComboBox>(widget, "TaskView");
            foreach (var name in new[] { "收件箱", "今日", "个人清单" })
            {
                view.SelectedItem = view.Items.Cast<object>().Single(i => i.ToString() == name);
                Assert.Contains(name == "个人清单" ? "新增到清单：个人清单" : "新增到" + name, Find<TextBlock>(widget, "QuickTaskDestination").Text!);
                Find<TextBox>(widget, "QuickTaskInput").Text = "快录-" + name; Click(Find<Button>(widget, "QuickTaskAdd"));
                await Until(() => service.State.Tasks.Any(t => t.Title == "快录-" + name));
                var task = service.State.Tasks.Single(t => t.Title == "快录-" + name);
                Assert.Equal(name == "个人清单" ? list.Id : (Guid?)null, task.ListId);
                if (name == "今日") Assert.Equal(DateTime.Today.AddHours(18), task.DueAt!.Value.LocalDateTime); else Assert.Null(task.DueAt);
            }
        }
        finally { window.Close(); }
        using var reopened = await Open(); Assert.Equal(3, reopened.State.Tasks.Length);
    }

    [AvaloniaFact]
    public async Task TaskFilters_ClearWithoutChangingView_CompactCardKeepsRoomForRows()
    {
        using var service = await Open(); await service.SaveTaskAsync(new("可见任务"));
        var widget = new TaskWidget(new(service, new FixtureCatalog())); var window = new Window { Content = widget, Width = 360, Height = 250 };
        window.Show(); window.UpdateLayout();
        try
        {
            Assert.False(Find<Expander>(widget, "TaskFilters").IsExpanded);
            var scroll = Find<StackPanel>(widget, "TaskRows").GetVisualAncestors().OfType<ScrollViewer>().First();
            Assert.True(scroll.Bounds.Height >= 60, $"Available rows height: {scroll.Bounds.Height}");
            var view = Find<ComboBox>(widget, "TaskView"); var selected = view.SelectedItem;
            Find<Expander>(widget, "TaskFilters").IsExpanded = true; window.UpdateLayout();
            Find<TextBox>(widget, "TaskSearch").Text = "missing"; await Until(() => Find<TextBlock>(widget, "TaskCount").Text == "0 项");
            Find<Expander>(widget, "TaskFilters").IsExpanded = false; window.UpdateLayout();
            Assert.True(Find<Button>(widget, "TaskClearFilters").IsEffectivelyVisible); Click(Find<Button>(widget, "TaskClearFilters"));
            await Until(() => Find<TextBlock>(widget, "TaskCount").Text == "1 项");
            Assert.Same(selected, view.SelectedItem); Assert.False(Find<Button>(widget, "TaskClearFilters").IsVisible);
            Find<Expander>(widget, "TaskFilters").IsExpanded = true; window.UpdateLayout();
            var manage = Find<Button>(widget, "TaskLists");
            var managementScroll = manage.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
            if (managementScroll is not null)
            {
                managementScroll.Offset = new Avalonia.Vector(0, managementScroll.Extent.Height);
                window.UpdateLayout();
            }
            var top = manage.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
            var bottom = manage.TranslatePoint(new Avalonia.Point(0, manage.Bounds.Height), window)!.Value.Y;
            Assert.True(top >= 0 && bottom <= window.Bounds.Height, $"Management button must be reachable: top={top}, bottom={bottom}, window={window.Bounds.Height}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task TaskManagement_InClippedCard_AllActionsCanBeScrolledIntoView()
    {
        using var service = await Open();
        var widget = new TaskWidget(new(service, new FixtureCatalog()));
        var host = new Border { Child = widget, Height = 218, Width = 520, ClipToBounds = true, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Content = host, Width = 800, Height = 700 }; window.Show(); window.UpdateLayout();
        try
        {
            Find<Expander>(widget, "TaskFilters").IsExpanded = true; window.UpdateLayout();
            var manage = Find<Button>(widget, "TaskLists");
            var scroll = manage.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
            if (scroll is not null) { scroll.Offset = new Vector(0, scroll.Extent.Height); window.UpdateLayout(); }
            var top = manage.TranslatePoint(new Point(0, 0), host)!.Value.Y;
            var bottom = manage.TranslatePoint(new Point(0, manage.Bounds.Height), host)!.Value.Y;
            Assert.True(top >= 0 && bottom <= host.Bounds.Height, $"Clipped card button: top={top}, bottom={bottom}, host={host.Bounds.Height}");
        }
        finally { window.Close(); }
    }

    [Fact]
    public void LegacyFileViewJson_DefaultsToAllFiles()
    {
        var view = JsonSerializer.Deserialize<FileViewState>("{\"Mode\":\"tabs\",\"Search\":\"old search\"}")!;
        Assert.False(view.UnassignedOnly); Assert.Equal("tabs", view.Mode); Assert.Equal("old search", view.Search);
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
