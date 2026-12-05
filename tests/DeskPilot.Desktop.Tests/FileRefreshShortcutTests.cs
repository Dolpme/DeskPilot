using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FileRefreshShortcutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotRefreshShortcut", Guid.NewGuid().ToString("N"));
    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Press(Window window, Key key)
    {
        var physical = key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.F5;
        window.KeyPress(key, RawInputModifiers.None, physical, key.ToString());
        window.KeyRelease(key, RawInputModifiers.None, physical, key.ToString()); window.UpdateLayout();
    }
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "Expected refresh route did not complete.");
    }

    [AvaloniaTheory]
    [InlineData(WorkspaceMode.Unified, false)]
    [InlineData(WorkspaceMode.Floating, false)]
    [InlineData(WorkspaceMode.Unified, true)]
    [InlineData(WorkspaceMode.Floating, true)]
    public async Task F5_RefreshesVisibleFileWorkspaceAndCurrentMappedSubdirectory(WorkspaceMode mode, bool browse)
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "refresh.db")); await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync();
        var root = Path.Combine(_dir, "portal"); var nested = Path.Combine(root, "nested");
        Directory.CreateDirectory(nested);
        var catalog = new Catalog(root, nested, _dir);
        if (browse)
        {
            var zone = DesktopZone.Create("mapped fixture", 100, DateTimeOffset.UtcNow);
            await service.SaveZoneAsync(zone, new(zone.Id, FolderPath: root));
            await service.SaveProfileAsync(service.State.ActiveProfile with { ZoneIds = [.. service.State.ActiveProfile.ZoneIds, zone.Id], FileView = new(SelectedZoneId: zone.Id) });
        }
        var context = new UiContext(service, catalog); await context.Files.RefreshAsync();
        using var presenter = new WorkspacePresenter(context); presenter.ShowWorkspace();
        if (mode == WorkspaceMode.Floating) await presenter.SwitchModeAsync(mode);
        var window = presenter.Windows.Single(w => w.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "FileSearch"));
        window.Activate(); window.UpdateLayout();
        var search = Find<TextBox>(window, "FileSearch");
        if (browse)
        {
            var tools = Find<Expander>(window, "FileTools"); tools.IsExpanded = true; window.UpdateLayout();
            window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "浏览映射目录"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => Find<TextBlock>(window, "FileBreadcrumb").Text == root);
            window.UpdateLayout();
            var folder = window.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is NormalizedPath path && path == NormalizedPath.From(nested));
            folder.Focus(); Press(window, Key.Enter);
            await Until(() => Find<TextBlock>(window, "FileBreadcrumb").Text == nested);
        }
        await Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);
        var memberships = service.State.Memberships.ToArray();
        catalog.NewContents = true; catalog.Calls.Clear();
        search.Focus(); Press(window, Key.F5);
        var expectedDirectory = browse ? nested : null;
        await Until(() => catalog.Calls.Contains(expectedDirectory));
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("file") && AutomationProperties.GetName(b) == "after.txt"));
        await Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("file") && AutomationProperties.GetName(b) == "after.txt");
        // Global visual references may retain a missing old path; raw directory browsing must re-enumerate.
        if (browse) Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("file") && AutomationProperties.GetName(b) == "before.txt");
        if (browse)
        {
            Assert.Equal(nested, Find<TextBlock>(window, "FileBreadcrumb").Text);
            Assert.DoesNotContain(catalog.Calls, path => path is null);
            Assert.Equal(memberships, service.State.Memberships);
        }
        Assert.True(search.IsFocused);
        Assert.Empty(catalog.Opened);
        // Production shutdown awaits pending view persistence before disposing services.
        await presenter.FlushAsync();
    }

    // Explicit adapter returns test metadata only; no application or user file is opened.
    private sealed class Catalog(string root, string nested, string desktop) : IFileCatalog
    {
        public bool NewContents { get; set; }
        public List<string?> Calls { get; } = [];
        public List<string> Opened { get; } = [];
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(directory);
            var entries = directory == root ? new[] { FileEntry.Create(nested, FileSystemEntryKind.Directory) } :
                new[] { FileEntry.Create(Path.Combine(directory ?? desktop, NewContents ? "after.txt" : "before.txt"), FileSystemEntryKind.File) };
            return Task.FromResult(new CatalogResult(entries, []));
        }
        public FileEntry Inspect(string path) => FileEntry.Create(path, FileSystemEntryKind.File);
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) { Opened.Add(path); return Task.CompletedTask; }
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
