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
            Assert.Equal(7, presenter.Windows.OfType<WidgetWindow>().Count());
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
}
