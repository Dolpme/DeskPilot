using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FileKeyboardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotFileKeyboard", Guid.NewGuid().ToString("N"));
    private async Task<(WorkbenchService Service, UiContext Context, RecordingCatalog Catalog, string Target)> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "keyboard.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync();
        var target = Path.Combine(_dir, "meeting.pdf"); var other = Path.Combine(_dir, "other.pdf");
        await File.WriteAllTextAsync(target, "keyboard fixture; never launch through Windows");
        await File.WriteAllTextAsync(other, "unrelated fixture");
        var catalog = new RecordingCatalog([FileEntry.Create(target, FileSystemEntryKind.File), FileEntry.Create(other, FileSystemEntryKind.File)]);
        var context = new UiContext(service, catalog); await context.Files.RefreshAsync();
        return (service, context, catalog, target);
    }
    private static T Find<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Press(Window window, Key key)
    {
        var physical = key == Key.Down ? PhysicalKey.ArrowDown : PhysicalKey.Enter;
        var symbol = key == Key.Down ? "ArrowDown" : "Enter";
        window.KeyPress(key, RawInputModifiers.None, physical, symbol);
        window.KeyRelease(key, RawInputModifiers.None, physical, symbol);
        window.UpdateLayout();
    }
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task SearchDownThenEnter_OpensOnlyFocusedFilteredFile(int presentation)
    {
        var opened = await Open(); using var service = opened.Service;
        var widget = new FileWidget(opened.Context);
        var window = new Window { Content = widget, Width = 800, Height = 650 }; window.Show(); window.UpdateLayout();
        try
        {
            var tools = Find<Avalonia.Controls.Primitives.ToggleButton>(window, "CompactFileTools");
            tools.IsChecked = true; window.UpdateLayout();
            Find<ComboBox>(window, "PresentationMode").SelectedIndex = presentation;
            tools.IsChecked = false; window.UpdateLayout();
            var memberships = service.State.Memberships;
            var search = Find<TextBox>(window, "FileSearch"); search.Focus(); search.Text = "meeting";
            // Enter in the query must never launch an arbitrary first match.
            Press(window, Key.Enter); Assert.Empty(opened.Catalog.Opened); Assert.True(search.IsFocused);
            Press(window, Key.Down);
            var result = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("file") && b.IsEffectivelyVisible);
            Assert.True(result.IsFocused); Assert.Equal("meeting.pdf", AutomationProperties.GetName(result));
            Assert.Empty(opened.Catalog.Opened);
            // Reproduce the queued text notification, persisted-view notification and catalog refresh.
            await widget.FlushAsync();
            await opened.Context.Files.RefreshAsync();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, Avalonia.Threading.DispatcherPriority.Background);
            result = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("file") && b.IsEffectivelyVisible);
            Assert.True(result.IsFocused); Assert.Equal("meeting.pdf", AutomationProperties.GetName(result));
            Assert.Empty(opened.Catalog.Opened);
            Press(window, Key.Enter);
            Assert.Equal(new[] { opened.Target }, opened.Catalog.Opened);
            Assert.Equal("meeting", search.Text);
            await widget.FlushAsync();
            Assert.Equal(memberships, service.State.Memberships);
            Assert.Equal("keyboard fixture; never launch through Windows", await File.ReadAllTextAsync(opened.Target));
        }
        finally { window.Close(); }
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SearchDown_DoesNotFocusCollapsedOrMissingResults(bool collapsed)
    {
        var opened = await Open(); using var service = opened.Service;
        var widget = new FileWidget(opened.Context);
        var window = new Window { Content = widget, Width = 800, Height = 650 }; window.Show(); window.UpdateLayout();
        try
        {
            if (collapsed)
            {
                var category = service.State.Zones.Single(z => z.Name == "文档").Id;
                window.GetVisualDescendants().OfType<Expander>().Single(e => Equals(e.Tag, category)).IsExpanded = false;
            }
            var search = Find<TextBox>(window, "FileSearch"); search.Focus(); search.Text = collapsed ? "meeting" : "no-match-fixture";
            Press(window, Key.Down);
            Assert.True(search.IsFocused); Assert.Empty(opened.Catalog.Opened);
            Press(window, Key.Enter); Assert.Empty(opened.Catalog.Opened);
            await widget.FlushAsync();
            if (collapsed)
            {
                var persisted = await new SqliteWorkbenchRepository(new SqliteDatabase(Path.Combine(_dir, "keyboard.db"))).LoadAsync();
                Assert.Contains(service.State.Zones.Single(z => z.Name == "文档").Id, persisted.ActiveProfile.FileView?.CollapsedZoneIds ?? []);
            }
        }
        finally { window.Close(); }
    }
    // Explicit test adapter: records the application launch boundary without starting user software.
    private sealed class RecordingCatalog(FileEntry[] entries) : IFileCatalog
    {
        public List<string> Opened { get; } = [];
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogResult(entries, []));
        public FileEntry Inspect(string path) => entries.Single(e => e.Path == NormalizedPath.From(path));
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) { Opened.Add(path); return Task.CompletedTask; }
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
