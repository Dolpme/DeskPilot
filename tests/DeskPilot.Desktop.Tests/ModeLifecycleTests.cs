using Avalonia.Headless.XUnit;
using Avalonia;
using Xunit;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Application.Services;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Workspaces;
using DeskPilot.Windows;
using Avalonia.Controls;
using Avalonia.VisualTree;
using DeskPilot.Desktop.Widgets;

namespace DeskPilot.Desktop.Tests;

public sealed class ModeLifecycleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    [AvaloniaFact]
    public async Task ExplorerRecovery_RecreatesEmbeddedEditorsAndPreservesPendingNotes()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "shell-recovery.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        await service.SaveNoteAsync(new(Guid.NewGuid(), "恢复便签", "旧内容", "sand", DateTimeOffset.UtcNow));
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var profile = service.State.ActiveProfile;
        foreach (var widget in profile.Widgets.Where(w => w.Kind is WidgetKind.Notes or WidgetKind.FileBrowser))
            await service.SaveWidgetAsync(profile.Id, widget with { Layer = WindowLayer.DesktopEmbedded });
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { });
        var before = presenter.Windows.OfType<WidgetWindow>().ToDictionary(w => w.WidgetId);
        var noteWindow = before.Values.Single(w => w.GetVisualDescendants().OfType<NotesWidget>().Any());
        noteWindow.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput").Text = "Explorer重启前尚未定时保存";

        await presenter.RecoverDesktopHostAsync();

        var after = presenter.Windows.OfType<WidgetWindow>().ToDictionary(w => w.WidgetId);
        Assert.Equal(5, after.Count);
        foreach (var widget in service.State.ActiveProfile.Widgets)
        {
            Assert.True(after[widget.Id].IsVisible);
            if (widget.Layer == WindowLayer.DesktopEmbedded)
                Assert.NotSame(before[widget.Id], after[widget.Id]);
            else
                Assert.Same(before[widget.Id], after[widget.Id]);
        }
        Assert.Equal("Explorer重启前尚未定时保存", Assert.Single((await new SqliteWorkbenchRepository(db).LoadAsync()).Document.Notes).Text);
        Assert.Equal("Explorer重启前尚未定时保存", after[noteWindow.WidgetId].GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput").Text);
        await presenter.RecoverDesktopHostAsync();
        Assert.Equal(5, presenter.Windows.OfType<WidgetWindow>().Count());
        Assert.Single(presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<FileWidget>());
    }
    [AvaloniaFact]
    public async Task RepeatedModeSwitch_ClosesOldWindowsAndSharesData()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var id = await service.SaveTaskAsync(new("跨窗口任务"));
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        Assert.Single(presenter.Windows);
        for (var i = 0; i < 4; i++)
        {
            await presenter.SwitchModeAsync(WorkspaceMode.Floating);
            Assert.Equal(5, presenter.Windows.OfType<WidgetWindow>().Count());
            Assert.Single(presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<FileWidget>());
            Assert.All(presenter.Windows, w => Assert.True(w.IsVisible));
            await presenter.SwitchModeAsync(WorkspaceMode.Unified);
            Assert.Single(presenter.Windows);
            Assert.True(presenter.Windows[0].IsVisible);
        }
        Assert.Equal(id, Assert.Single(service.State.Tasks).Id);
    }
    [AvaloniaFact]
    public async Task ModeAndWorkspaceSwitch_FlushPendingNoteBeforeClosingEditor()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var note = new StickyNote(Guid.NewGuid(), "待保存", "旧内容", "sand", DateTimeOffset.UtcNow);
        await service.SaveNoteAsync(note);
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        var editor = presenter.Windows.Single().GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput");
        editor.Text = "切换模式前的编辑";
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        Assert.Equal("切换模式前的编辑", Assert.Single(service.State.Document.Notes).Text);
        editor = presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<TextBox>().Single(t => t.Name == "NoteTextInput");
        editor.Text = "切换空间前的编辑";
        await presenter.SelectProfileAsync(service.State.Document.Profiles[1].Id);
        Assert.Equal("切换空间前的编辑", Assert.Single((await new SqliteWorkbenchRepository(db).LoadAsync()).Document.Notes).Text);
    }
    [AvaloniaFact]
    public async Task NarrowWorkspace_KeepsModeSwitchInsideWindow()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single();
        window.Width = 860;
        window.Height = 620;
        await Task.Delay(80);
        var mode = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SwitchFloating");
        var position = mode.TranslatePoint(default, window);
        Assert.NotNull(position);
        Assert.True(position.Value.X >= 0);
        Assert.True(position.Value.X + mode.Bounds.Width <= window.Width);
        Assert.True(position.Value.Y + mode.Bounds.Height < window.Height);
    }
    [AvaloniaFact]
    public async Task FloatingController_TracksHiddenWidgetWithoutLosingLatestGeometry()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        await presenter.OpenDesktopManagerAsync();
        var widget = service.State.ActiveProfile.Widgets.First(w => w.Kind == WidgetKind.Todo);
        await service.SaveWidgetAsync(service.State.ActiveProfile.Id, widget with
        {
            IsVisible = false,
            X = 220,
            Y = 180
        });
        await Task.Delay(60);
        var controller = presenter.Windows.Single(w => w is not WidgetWindow);
        var check = controller.GetVisualDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, "待办事项"));
        Assert.False(check.IsChecked);
        check.IsChecked = true;
        await Task.Delay(60);
        var actual = service.State.ActiveProfile.Widgets.Single(w => w.Id == widget.Id);
        Assert.True(actual.IsVisible);
        Assert.Equal(220, actual.X);
        Assert.Equal(180, actual.Y);
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
    [AvaloniaFact]
    public async Task HidingFloatingNotes_PersistsPendingTextBeforeDestroyingEditor()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        await service.SaveNoteAsync(new(Guid.NewGuid(), "便签", "旧内容", "sand", DateTimeOffset.UtcNow));
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var noteWindow = presenter.Windows.OfType<WidgetWindow>().Single(w => w.GetVisualDescendants().OfType<NotesWidget>().Any());
        noteWindow.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput").Text = "关闭前必须落盘";
        var profile = service.State.ActiveProfile;
        var widget = profile.Widgets.Single(w => w.Id == noteWindow.WidgetId);
        await service.SaveWidgetAsync(profile.Id, widget with { IsVisible = false });
        for(var i = 0; i < 100 && presenter.Windows.Contains(noteWindow); i++) await Task.Delay(5);
        Assert.DoesNotContain(noteWindow, presenter.Windows);
        Assert.Equal("关闭前必须落盘", Assert.Single((await new SqliteWorkbenchRepository(db).LoadAsync()).Document.Notes).Text);
    }
    [AvaloniaFact]
    public async Task UnifiedFiles_RespectProfileCategoryVisibilityWithoutChangingGlobalMembership()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var profile = service.State.ActiveProfile;
        var zone = service.State.Zones.Single(z => z.Id == profile.ZoneIds[0]);
        var path = Path.Combine(_dir, "hidden-category-file.pdf");
        await File.WriteAllTextAsync(path, "real fixture");
        await service.AssignFilesAsync([path], zone.Id);
        await service.SaveProfileAsync(profile with { ZoneIds = profile.ZoneIds.Where(id => id != zone.Id).ToArray() });
        await Task.Delay(80);
        var buttons = presenter.Windows.Single().GetVisualDescendants().OfType<Button>().ToArray();
        Assert.DoesNotContain(buttons, b => b.Classes.Contains("categoryKey") && b.Tag is Guid id && id == zone.Id);
        Assert.Contains(buttons, b => b.Classes.Contains("categoryKey") && b.Tag is Guid id && id == profile.ZoneIds[1]);
        Assert.Equal(zone.Id, Assert.Single(service.State.Memberships).ZoneId);
    }
    [AvaloniaFact]
    public async Task DisplayChange_RecoversUnifiedWindowFromDisconnectedScreen()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        var window = presenter.Windows.Single();
        window.Position = new PixelPoint(18000, 14000);
        presenter.RecoverDisplays();
        var screen = window.Screens.Primary!;
        Assert.InRange(window.Position.X, screen.WorkingArea.X, screen.WorkingArea.Right - 1);
        Assert.InRange(window.Position.Y, screen.WorkingArea.Y, screen.WorkingArea.Bottom - 1);
        await presenter.FlushAsync();
        Assert.Equal(window.Position.X, (await new SqliteWorkbenchRepository(db).LoadAsync()).ActiveProfile.UnifiedWindow!.X);
    }
    [AvaloniaFact]
    public async Task CatalogRefresh_UpdatesWorkspaceFileSummary()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        Directory.CreateDirectory(Path.Combine(_dir, "mapped"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "mapped", "real-file.txt"), "summary fixture");
        await service.AddZoneAsync("Mapped", Path.Combine(_dir, "mapped"));
        var context = new UiContext(service, new WindowsFileCatalog());
        using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace();
        await context.Files.RefreshAsync();
        await Task.Delay(80);
        var summary = presenter.Windows.Single().GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.EndsWith("项文件", StringComparison.Ordinal) == true);
        Assert.Equal($"0 项待办 · {context.Files.Files.Length} 项文件", summary.Text);
    }
    private sealed class DelayedRepository(IWorkbenchRepository inner) : IWorkbenchRepository
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default)
        {
            if((state.Document.Notes.Any(n => n.Text == "first edit") || state.Document.Profiles.Any(p=>p.Widgets.Any(w=>w.X==1234))) && !Entered.Task.IsCompleted)
            {
                Entered.SetResult();
                await Continue.Task.WaitAsync(cancellationToken);
            }
            await inner.SaveAsync(state, cancellationToken);
        }
        public Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);
        public Task BackupAsync(string path, CancellationToken cancellationToken = default) => inner.BackupAsync(path, cancellationToken);
        public Task RestoreAsync(string path, CancellationToken cancellationToken = default) => inner.RestoreAsync(path, cancellationToken);
        public Task ExportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ExportConfigurationAsync(path, cancellationToken);
        public Task ImportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ImportConfigurationAsync(path, cancellationToken);
    }
    [AvaloniaFact]
    public async Task FlushWindow_WaitsForGeometryWriteAlreadyInProgress()
    {
        var db=new SqliteDatabase(Path.Combine(_dir,"geometry.db"));await db.InitializeAsync();
        var repository=new DelayedRepository(new SqliteWorkbenchRepository(db));
        using var service=new WorkbenchService(repository,new SystemClock());await service.InitializeAsync();
        var state=service.State.ActiveProfile.Widgets.First(w=>w.Kind==WidgetKind.Todo);
        var window=new WidgetWindow(new(service,new WindowsFileCatalog()),service.State.ActiveProfile.Id,state);window.Show();
        Task? first=null;Task? second=null;
        try
        {
            for(var i=0;i<100 && service.State.ActiveProfile.Widgets.Single(w=>w.Id==state.Id).DisplayId is null;i++)await Task.Delay(10);
            window.Position=new PixelPoint(1234,180);
            first=window.FlushAsync();await repository.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            second=window.FlushAsync();
            Assert.False(second.IsCompleted,"Final flush must wait for the outstanding geometry write.");
            repository.Continue.TrySetResult();await Task.WhenAll(first,second);
            Assert.Equal(1234,(await new SqliteWorkbenchRepository(db).LoadAsync()).ActiveProfile.Widgets.Single(w=>w.Id==state.Id).X);
        }
        finally { repository.Continue.TrySetResult();if(first is not null)await first;if(second is not null)await second;window.CloseForTransition(); }
    }
    [AvaloniaFact]
    public async Task HideWhileSaveInFlight_DrainsEditsMadeDuringPersistence()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        var repository = new DelayedRepository(new SqliteWorkbenchRepository(db));
        using var service = new WorkbenchService(repository, new SystemClock());
        await service.InitializeAsync();
        await service.SaveNoteAsync(new(Guid.NewGuid(), "便签", "original", "sand", DateTimeOffset.UtcNow));
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace();
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var window = presenter.Windows.OfType<WidgetWindow>().Single(w => w.GetVisualDescendants().OfType<NotesWidget>().Any());
        var editor = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput");
        editor.Text = "first edit";
        var profile = service.State.ActiveProfile;
        var widget = profile.Widgets.Single(w => w.Id == window.WidgetId);
        await service.SaveWidgetAsync(profile.Id, widget with { IsVisible = false });
        await repository.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        editor.Text = "latest edit during write";
        repository.Continue.SetResult();
        for(var i=0; i<100 && presenter.Windows.Contains(window); i++) await Task.Delay(10);
        Assert.DoesNotContain(window, presenter.Windows);
        Assert.Equal("latest edit during write", Assert.Single((await new SqliteWorkbenchRepository(db).LoadAsync()).Document.Notes).Text);
    }
}
