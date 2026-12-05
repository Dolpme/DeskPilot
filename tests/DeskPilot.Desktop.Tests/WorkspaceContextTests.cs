using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

public sealed class WorkspaceContextTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotWorkspaceContext", Guid.NewGuid().ToString("N"));
    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static Window Owner(WorkspacePresenter presenter, string name) =>
        presenter.Windows.Single(w => w.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name));
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "Expected workspace context did not arrive.");
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TaskViewAndSecondNote_SurviveModesProfilesAndRepositoryReopen(bool customList)
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "context.db")); await db.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(db);
        using var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        var profileId = service.State.ActiveProfile.Id;
        var otherId = service.State.Document.Profiles.First(p => p.Id != profileId).Id;
        var list = new TaskList(Guid.NewGuid(), "context list fixture"); await service.SaveListAsync(list);
        await service.SaveNoteAsync(new(Guid.NewGuid(), "first fixture", "first body", "sand", DateTimeOffset.UtcNow));
        await service.SaveNoteAsync(new(Guid.NewGuid(), "second fixture", "second body", "rose", DateTimeOffset.UtcNow));
        using (var presenter = new WorkspacePresenter(new(service, new EmptyCatalog())))
        {
            presenter.ShowWorkspace(); var window = presenter.Windows.Single(); window.UpdateLayout();
            Find<ComboBox>(window, "TaskView").SelectedIndex = customList ? 6 : 1;
            Find<Expander>(window, "TaskFilters").IsExpanded = true; window.UpdateLayout();
            Find<TextBox>(window, "TaskSearch").Text = "context";
            Find<ComboBox>(window, "NoteSelector").SelectedIndex = 1;
            await Until(() => Find<TextBox>(window, "NoteTitleInput").Text == "second fixture");
            await presenter.SwitchModeAsync(WorkspaceMode.Floating);
            void AssertContext()
            {
                var taskWindow = Owner(presenter, "TaskView"); var noteWindow = Owner(presenter, "NoteSelector");
                Find<Expander>(taskWindow, "TaskFilters").IsExpanded = true; taskWindow.UpdateLayout(); noteWindow.UpdateLayout();
                Assert.Equal(customList ? list.Name : "今日", Find<ComboBox>(taskWindow, "TaskView").SelectedItem!.ToString());
                Assert.Equal("context", Find<TextBox>(taskWindow, "TaskSearch").Text);
                Assert.Equal("second fixture", Find<TextBox>(noteWindow, "NoteTitleInput").Text);
                Assert.Equal("second body", Find<TextBox>(noteWindow, "NoteTextInput").Text);
            }
            AssertContext();
            var tasks = Owner(presenter, "QuickTaskInput");
            Find<TextBox>(tasks, "QuickTaskInput").Text = "context recorded fixture";
            Find<Button>(tasks, "QuickTaskAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => service.State.Tasks.Length == 1);
            await presenter.SelectProfileAsync(otherId);
            var other = Owner(presenter, "TaskView");
            Assert.Equal("收件箱", Find<ComboBox>(other, "TaskView").SelectedItem!.ToString());
            Assert.Equal("first fixture", Find<TextBox>(Owner(presenter, "NoteSelector"), "NoteTitleInput").Text);
            await presenter.SelectProfileAsync(profileId); AssertContext();
            await presenter.SwitchModeAsync(WorkspaceMode.Unified); AssertContext();
            await presenter.FlushAsync();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        }
        var task = Assert.Single((await repository.LoadAsync()).Tasks);
        Assert.Equal(customList ? list.Id : (Guid?)null, task.ListId);
        if (!customList) Assert.Equal(DateTime.Today.AddHours(18), task.DueAt!.Value.LocalDateTime);
        using var reopened = new WorkbenchService(repository, new SystemClock()); await reopened.InitializeAsync();
        using var restored = new WorkspacePresenter(new(reopened, new EmptyCatalog()));
        restored.ShowWorkspace(); var restoredWindow = restored.Windows.Single(); restoredWindow.UpdateLayout();
        Assert.Equal(customList ? list.Name : "今日", Find<ComboBox>(restoredWindow, "TaskView").SelectedItem!.ToString());
        Find<Expander>(restoredWindow, "TaskFilters").IsExpanded = true; restoredWindow.UpdateLayout();
        Assert.Equal("context", Find<TextBox>(restoredWindow, "TaskSearch").Text);
        Assert.Equal("second fixture", Find<TextBox>(restoredWindow, "NoteTitleInput").Text);
        await restored.FlushAsync();
    }

    [AvaloniaFact]
    public async Task DeletedSelections_FallBackWithoutLosingSharedContent()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "fallback.db")); await db.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(db);
        using var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        await service.SaveNoteAsync(new(Guid.NewGuid(), "remaining fixture", "unchanged body", "sand", DateTimeOffset.UtcNow));
        await service.SaveTaskViewAsync(service.State.ActiveProfile.Id, new("List", Guid.NewGuid()));
        await service.SaveNoteViewAsync(service.State.ActiveProfile.Id, new(Guid.NewGuid()));
        using var presenter = new WorkspacePresenter(new(service, new EmptyCatalog())); presenter.ShowWorkspace();
        var window = presenter.Windows.Single(); window.UpdateLayout();
        Assert.Equal("收件箱", Find<ComboBox>(window, "TaskView").SelectedItem!.ToString());
        Assert.Equal("remaining fixture", Find<TextBox>(window, "NoteTitleInput").Text);
        Assert.Equal("unchanged body", Find<TextBox>(window, "NoteTextInput").Text);
        await presenter.FlushAsync();
        var persisted = await repository.LoadAsync();
        Assert.Equal("Inbox", persisted.ActiveProfile.TaskView!.View);
        Assert.Equal(Assert.Single(persisted.Document.Notes).Id, persisted.ActiveProfile.NoteView!.SelectedNoteId);
    }

    [AvaloniaFact]
    public async Task PinnedNote_FlushCannotOverwriteAggregateNoteSelection()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "pinned.db")); await db.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(db);
        using var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        var pinned = new StickyNote(Guid.NewGuid(), "pinned fixture", "pinned body", "sand", DateTimeOffset.UtcNow);
        var aggregate = new StickyNote(Guid.NewGuid(), "aggregate fixture", "aggregate body", "rose", DateTimeOffset.UtcNow);
        await service.SaveNoteAsync(pinned); await service.SaveNoteAsync(aggregate);
        await service.SaveNoteViewAsync(service.State.ActiveProfile.Id, new(aggregate.Id));
        var state = service.State.ActiveProfile.Widgets.First(w => w.Kind == WidgetKind.Notes) with { NoteId = pinned.Id };
        var window = new WidgetWindow(new(service, new EmptyCatalog()), service.State.ActiveProfile.Id, state);
        window.Show(); window.UpdateLayout();
        try
        {
            Assert.Equal("pinned fixture", Find<TextBox>(window, "NoteTitleInput").Text);
            await window.FlushContentAsync();
            Assert.Equal(aggregate.Id, (await repository.LoadAsync()).ActiveProfile.NoteView!.SelectedNoteId);
        }
        finally { window.CloseForTransition(); }
    }

    private sealed class EmptyCatalog : IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogResult([], []));
        public FileEntry Inspect(string path) => throw new FileNotFoundException();
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
