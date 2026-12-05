using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FileTileLayoutTests
{
    [AvaloniaTheory]
    [InlineData(0, 1)]
    [InlineData(0, 3)]
    [InlineData(0, 6)]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    [InlineData(1, 6)]
    public async Task ResponsiveCards_IgnoreLegacyColumnCountAndKeepResizeFocusAndIdentity(int presentation, int columns)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotTileLayout", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = new SqliteDatabase(Path.Combine(directory, "test.db"));
        await database.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        var entries = Enumerable.Range(1, 8).Select(i =>
            FileEntry.Create(Path.Combine(directory, $"layout-{i}.pdf"), FileSystemEntryKind.File)).ToArray();
        foreach (var entry in entries) await File.WriteAllTextAsync(entry.Path.Value, "isolated fixture");
        var category = service.State.Zones.Single(z => z.Name == "文档");
        await service.SaveZoneAsync(category, new(category.Id, Columns: columns));
        await service.AssignFilesAsync(entries.Select(e => e.Path.Value), category.Id);
        var context = new UiContext(service, new LayoutCatalog(entries));
        await context.Files.RefreshAsync();
        var widget = new FileWidget(context);
        var window = new Window { Content = widget, Width = 760, Height = 720 };
        window.Show();
        try
        {
            window.UpdateLayout();
            var toolsToggle = widget.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "CompactFileTools");
            toolsToggle.IsChecked = true; window.UpdateLayout();
            widget.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PresentationMode").SelectedIndex = presentation;
            toolsToggle.IsChecked = false; window.UpdateLayout();
            if (presentation == 1)
                widget.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "CategoryNavigation")
                    .Children.OfType<Button>().Single(b => Equals(b.Tag, category.Id))
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            // Finish the view switch and its persistence before recording the resize baseline.
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            await widget.FlushAsync();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            var tiles = widget.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("file")).ToArray();
            Assert.Equal(8, tiles.Length);
            var panel = Assert.IsType<WrapPanel>(tiles[0].Parent);
            AssertResponsiveCards(tiles, panel);
            Assert.True(tiles[0].Focus());
            var renders = widget.RenderCount;

            window.Width = 440;
            await WaitForClientWidth(window, 440);
            var resized = widget.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("file")).ToArray();
            Assert.Equal(tiles, resized);
            Assert.Equal(renders, widget.RenderCount);
            Assert.True(tiles[0].IsFocused);
            AssertResponsiveCards(resized, panel);
            Assert.True(panel.Bounds.Width <= window.ClientSize.Width + 1,
                $"client={window.ClientSize}; panel={panel.Bounds}");

            window.Width = 760;
            await WaitForClientWidth(window, 760);
            Assert.Equal(tiles, widget.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("file")).ToArray());
            AssertResponsiveCards(tiles, panel);

            window.Width = 2400;
            await WaitForClientWidth(window, 2400);
            Assert.Equal(tiles, widget.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("file")).ToArray());
            Assert.Equal(renders, widget.RenderCount);
            Assert.True(tiles[0].IsFocused);
            AssertResponsiveCards(tiles, panel);
            Assert.InRange(panel.Bounds.X, 0, 1);
            Assert.Equal(columns, service.State.Document.ZoneOptions.Single(o => o.ZoneId == category.Id).Columns);
        }
        finally
        {
            window.Close();
            service.Dispose();
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task SmallGroups_UseAvailableWidthWithoutAutoMeasureFeedback(int count)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotSmallTileLayout", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = new SqliteDatabase(Path.Combine(directory, "test.db"));
        await database.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        var entries = Enumerable.Range(1, count).Select(i =>
            FileEntry.Create(Path.Combine(directory, $"small-{i}.pdf"), FileSystemEntryKind.File)).ToArray();
        foreach (var entry in entries) await File.WriteAllTextAsync(entry.Path.Value, "isolated fixture");
        var category = service.State.Zones.Single(z => z.Name == "文档");
        await service.AssignFilesAsync(entries.Select(e => e.Path.Value), category.Id);
        var context = new UiContext(service, new LayoutCatalog(entries));
        await context.Files.RefreshAsync();
        var widget = new FileWidget(context);
        var window = new Window { Content = widget, Width = 2400, Height = 720 };
        window.Show();
        try
        {
            // Exclude initial queued view notifications from the layout stability baseline.
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            await widget.FlushAsync();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            var tiles = widget.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("file")).ToArray();
            Assert.Equal(count, tiles.Length);
            var panel = Assert.IsType<WrapPanel>(tiles[0].Parent);
            AssertResponsiveCards(tiles, panel);
            var bounds = panel.Bounds;
            var renders = widget.RenderCount;
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            Assert.Equal(bounds, panel.Bounds);
            Assert.Equal(renders, widget.RenderCount);
            var operations = widget.GetVisualDescendants().OfType<StackPanel>().Single(b => b.Name == "FileOperationArea");
            Assert.InRange(operations.Bounds.Width, 1, widget.Bounds.Width);
            Assert.InRange(operations.Bounds.X, 0, 1);
            window.Width = 440;
            await WaitForClientWidth(window, 440);
            Assert.True(operations.Bounds.Right <= widget.Bounds.Width + 1);
            AssertResponsiveCards(tiles, panel);
        }
        finally { window.Close(); service.Dispose(); Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task CategorySelection_RestoresSavedSortWithoutOverwritingOtherCategories()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotCategorySort", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = new SqliteDatabase(Path.Combine(directory, "test.db"));
        await database.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        var expected = new[]
        {
            (Name: "文档", File: "report.pdf", Sort: "modified", Index: 1),
            (Name: "图像", File: "photo.png", Sort: "custom", Index: 3),
            (Name: "代码资料", File: "source.cs", Sort: "type", Index: 2)
        }.Select(e => (Zone: service.State.Zones.Single(z => z.Name == e.Name), e.File, e.Sort, e.Index)).ToArray();
        var entries = expected.Select(e => FileEntry.Create(Path.Combine(directory, e.File), FileSystemEntryKind.File)).ToArray();
        foreach (var item in expected)
        {
            var path = Path.Combine(directory, item.File);
            await File.WriteAllTextAsync(path, "unchanged " + item.File);
            await service.AssignFilesAsync([path], item.Zone.Id);
            await service.SaveZoneAsync(item.Zone, new(item.Zone.Id, Sort: item.Sort));
        }
        var memberships = service.State.Memberships;
        var context = new UiContext(service, new LayoutCatalog(entries));
        await context.Files.RefreshAsync();
        var widget = new FileWidget(context);
        var window = new Window { Content = widget, Width = 800, Height = 700 };
        window.Show();
        async Task Settle(FileWidget current, Window host)
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            await current.FlushAsync();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            host.UpdateLayout();
        }
        ComboBox SortControl(FileWidget current) => current.GetVisualDescendants().OfType<ComboBox>()
            .Single(c => c.Items.Cast<object>().Any(i => Equals(i, "自定义顺序")));
        void AssertSavedSorts()
        {
            foreach (var item in expected)
                Assert.Equal(item.Sort, service.State.Document.ZoneOptions.Single(o => o.ZoneId == item.Zone.Id).Sort);
            Assert.Equal(memberships, service.State.Memberships);
        }
        try
        {
            window.UpdateLayout();
            widget.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "CompactFileTools").IsChecked = true;
            window.UpdateLayout();
            foreach (var item in expected)
            {
                widget.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "CategoryNavigation")
                    .Children.OfType<Button>().Single(b => Equals(b.Tag, item.Zone.Id))
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle(widget, window);
                Assert.Equal(item.Index, SortControl(widget).SelectedIndex);
                AssertSavedSorts();
            }
            await context.Files.RefreshAsync(); await Settle(widget, window);
            Assert.Equal(expected[^1].Index, SortControl(widget).SelectedIndex);
            AssertSavedSorts();
        }
        finally { window.Close(); }
        var replacement = new FileWidget(context);
        var second = new Window { Content = replacement, Width = 800, Height = 700 };
        second.Show();
        try
        {
            second.UpdateLayout();
            replacement.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "CompactFileTools").IsChecked = true;
            second.UpdateLayout();
            await Settle(replacement, second);
            Assert.Equal(expected[^1].Index, SortControl(replacement).SelectedIndex);
            AssertSavedSorts();
            foreach (var item in expected.Reverse())
            {
                replacement.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "CategoryNavigation")
                    .Children.OfType<Button>().Single(b => Equals(b.Tag, item.Zone.Id))
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle(replacement, second);
                Assert.Equal(item.Index, SortControl(replacement).SelectedIndex);
                AssertSavedSorts();
            }
            var saved = await new SqliteWorkbenchRepository(database).LoadAsync();
            foreach (var item in expected)
            {
                Assert.Equal(item.Sort, saved.Document.ZoneOptions.Single(o => o.ZoneId == item.Zone.Id).Sort);
                Assert.Equal("unchanged " + item.File, await File.ReadAllTextAsync(Path.Combine(directory, item.File)));
            }
        }
        finally { second.Close(); service.Dispose(); Directory.Delete(directory, true); }
    }

    private static void AssertResponsiveCards(Button[] rows, WrapPanel panel)
    {
        Assert.Equal(Avalonia.Layout.Orientation.Horizontal, panel.Orientation);
        foreach (var card in rows)
        {
            Assert.Contains("fileCard", card.Classes);
            Assert.True(card.Bounds.Width > 100 && card.Bounds.Width <= 160 && card.Bounds.Height >= 112, $"File cards must retain readable, bounded dimensions: {card.Bounds}");
            Assert.InRange(card.Bounds.X, 0, panel.Bounds.Width);
            Assert.True(card.Bounds.Right <= panel.Bounds.Width + 1, $"File card overflows its group: {card.Bounds}; panel={panel.Bounds}");
            Assert.IsType<DeskPilot.Desktop.Controls.FileItemCard>(card.Content);
        }
        for (var i = 0; i < rows.Length; i++)
        for (var j = i + 1; j < rows.Length; j++)
            Assert.False(rows[i].Bounds.Intersects(rows[j].Bounds), $"File cards must not overlap: {rows[i].Bounds}; {rows[j].Bounds}");
        foreach (var row in rows.GroupBy(card => Math.Round(card.Bounds.Y)))
            Assert.InRange(row.Count(), 1, Math.Max(1, (int)(panel.Bounds.Width / 106)));
        if (panel.Bounds.Width < 252)
            Assert.All(rows, card => Assert.InRange(card.Bounds.X, 0, 1));
    }

    private static async Task WaitForClientWidth(Window window, double width)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (Math.Abs(window.ClientSize.Width - width) > 1 && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(20);
        window.UpdateLayout();
        Assert.InRange(Math.Abs(window.ClientSize.Width - width), 0, 1);
    }

    private sealed class LayoutCatalog(FileEntry[] entries) : IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CatalogResult(entries, []));
        public FileEntry Inspect(string path) => entries.Single(e => e.Path == NormalizedPath.From(path));
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
