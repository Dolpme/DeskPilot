using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class DailyWorkflowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotDailyWorkflow", Guid.NewGuid().ToString("N"));
    private async Task<(WorkbenchService Service, SqliteWorkbenchRepository Repository)> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "workflow.db")); await db.InitializeAsync();
        var repo = new SqliteWorkbenchRepository(db);
        var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        return (service, repo);
    }
    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Shortcut(Window window, Key key, RawInputModifiers modifiers)
    {
        var physical = Enum.Parse<PhysicalKey>(key.ToString());
        window.KeyPress(key, modifiers, physical, key.ToString()); window.KeyRelease(key, modifiers, physical, key.ToString()); window.UpdateLayout();
    }
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "Expected workflow state did not arrive.");
    }

    [AvaloniaTheory]
    [InlineData(WorkspaceMode.Unified)]
    [InlineData(WorkspaceMode.Floating)]
    public async Task Shortcuts_ReachSharedInputsAndPersistPriorNoteBeforeCreatingNext(WorkspaceMode mode)
    {
        var opened = await Open(); using var service = opened.Service;
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); await presenter.SwitchModeAsync(mode);
        await Task.Delay(80);
        Window Owner(string name) => presenter.Windows.Single(w => w.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name));
        var fileWindow = Owner("FileSearch"); fileWindow.Activate();
        fileWindow.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible).Focus();
        var search = Find<TextBox>(fileWindow, "FileSearch"); search.Text = "first query";
        Shortcut(fileWindow, Key.F, RawInputModifiers.Control);
        Assert.True(search.IsFocused); Assert.Equal("first query", search.SelectedText);
        var taskWindow = Owner("QuickTaskInput"); taskWindow.Activate();
        Find<ComboBox>(taskWindow, "TaskView").Focus();
        var taskView = Find<ComboBox>(taskWindow, "TaskView").SelectedItem;
        Shortcut(taskWindow, Key.T, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(Find<TextBox>(taskWindow, "QuickTaskInput").IsFocused);
        Assert.Same(taskView, Find<ComboBox>(taskWindow, "TaskView").SelectedItem);
        var noteWindow = Owner("NoteCreate"); noteWindow.Activate();
        Find<Button>(noteWindow, "NoteCreate").Focus();
        Shortcut(noteWindow, Key.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Until(() => service.State.Document.Notes.Length == 1);
        await Until(() => Find<TextBox>(noteWindow, "NoteTextInput").IsFocused);
        Find<TextBox>(noteWindow, "NoteTextInput").Text = "typed workflow fixture";
        Shortcut(noteWindow, Key.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Until(() => service.State.Document.Notes.Length == 2);
        await presenter.FlushAsync();
        var persisted = await opened.Repository.LoadAsync();
        Assert.Contains(persisted.Document.Notes, n => n.Text == "typed workflow fixture");
        Assert.Equal(2, persisted.Document.Notes.Length);
        Assert.Empty(persisted.Tasks);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QuickCapture_SlowSaveRejectsDuplicateAndKeepsNewTyping(bool retypeSameTitle)
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { Delay = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single();
        var input = Find<TextBox>(window, "QuickTaskInput"); var add = Find<Button>(window, "QuickTaskAdd");
        try
        {
            input.Text = "first task"; Click(add);
            await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Click(add);
            input.Text = "next task";
            if (retypeSameTitle) input.Text = "first task";
            var expected = input.Text;
            repo.Continue.TrySetResult();
            await Until(() => service.State.Tasks.Length == 1); await Task.Delay(50);
            Assert.Equal(expected, input.Text);
            Assert.Single((await opened.Repository.LoadAsync()).Tasks);
            Click(add); await Until(() => service.State.Tasks.Length == 2);
            Assert.Equal(2, (await opened.Repository.LoadAsync()).Tasks.Length);
        }
        finally { repo.Continue.TrySetResult(); }
    }

    [AvaloniaFact]
    public async Task QuickCapture_DifferentInputsSubmittedDuringSlowSaveBothPersist()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { Delay = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single();
        var input = Find<TextBox>(window, "QuickTaskInput"); var add = Find<Button>(window, "QuickTaskAdd");
        try
        {
            input.Text = "first task"; Click(add);
            await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            input.Text = "queued task"; Click(add); Click(add);
            repo.Continue.TrySetResult();
            await Until(() => service.State.Tasks.Length == 2);
            var tasks = (await opened.Repository.LoadAsync()).Tasks;
            Assert.Equal(2, tasks.Length);
            Assert.Contains(tasks, t => t.Title == "first task");
            Assert.Contains(tasks, t => t.Title == "queued task");
        }
        finally { repo.Continue.TrySetResult(); }
    }

    [AvaloniaFact]
    public async Task QuickCapture_ComponentFlushWaitsForInFlightPersistence()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { Delay = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var state = service.State.ActiveProfile.Widgets.First(w => w.Kind == WidgetKind.Todo);
        var window = new WidgetWindow(new(service, new WindowsFileCatalog()), service.State.ActiveProfile.Id, state);
        window.Show(); window.UpdateLayout(); Task? flush = null;
        try
        {
            Find<TextBox>(window, "QuickTaskInput").Text = "first task";
            Click(Find<Button>(window, "QuickTaskAdd"));
            await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            flush = window.FlushContentAsync();
            Assert.False(flush.IsCompleted, "Closing must wait for the submitted task to persist.");
            repo.Continue.TrySetResult(); await flush;
            Assert.Equal("first task", Assert.Single((await opened.Repository.LoadAsync()).Tasks).Title);
        }
        finally { repo.Continue.TrySetResult(); if (flush is not null) await flush; window.CloseForTransition(); }
    }

    [AvaloniaFact]
    public async Task QuickCapture_SaveFailureKeepsTextAndAllowsRetry()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { FailNext = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var context = new UiContext(service, new WindowsFileCatalog()); string? error = null;
        using var presenter = new WorkspacePresenter(context); presenter.ShowWorkspace();
        context.ReportStatus = message => error = message;
        var window = presenter.Windows.Single(); var input = Find<TextBox>(window, "QuickTaskInput");
        input.Text = "retry fixture"; Click(Find<Button>(window, "QuickTaskAdd"));
        await Until(() => error is not null);
        Assert.Equal("retry fixture", input.Text); Assert.Empty((await opened.Repository.LoadAsync()).Tasks);
        Click(Find<Button>(window, "QuickTaskAdd")); await Until(() => service.State.Tasks.Length == 1);
        Assert.Equal("retry fixture", Assert.Single((await opened.Repository.LoadAsync()).Tasks).Title);
    }


    [AvaloniaFact]
    public async Task QuickCapture_CompletedFailureBlocksTransitionUntilOriginalSubmissionCanPersist()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { FailNext = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var context = new UiContext(service, new WindowsFileCatalog()); string? error = null;
        using var presenter = new WorkspacePresenter(context); presenter.ShowWorkspace();
        context.ReportStatus = message => error = message;
        var window = presenter.Windows.Single();
        Find<ComboBox>(window, "TaskView").SelectedIndex = 1;
        var input = Find<TextBox>(window, "QuickTaskInput"); input.Text = "failed today fixture";
        Click(Find<Button>(window, "QuickTaskAdd")); await Until(() => error is not null);
        // The first failure has fully completed before the destructive transition.
        repo.FailNext = true;
        await Assert.ThrowsAsync<IOException>(() => presenter.SwitchModeAsync(WorkspaceMode.Floating));
        Assert.Equal(WorkspaceMode.Unified, service.State.ActiveProfile.Mode);
        Assert.Contains(window, presenter.Windows); Assert.True(window.IsVisible);
        Assert.Equal("failed today fixture", input.Text); Assert.Empty((await opened.Repository.LoadAsync()).Tasks);
        Find<ComboBox>(window, "TaskView").SelectedIndex = 0;
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var task = Assert.Single((await opened.Repository.LoadAsync()).Tasks);
        Assert.Equal("failed today fixture", task.Title);
        Assert.Equal(DateTime.Today.AddHours(18), task.DueAt!.Value.LocalDateTime);
        await presenter.FlushAsync();
        Assert.Single((await opened.Repository.LoadAsync()).Tasks);
    }

    [AvaloniaFact]
    public async Task QuickCapture_FailedEarlierSubmissionSurvivesNewerSuccessfulInput()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { FailNext = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var context = new UiContext(service, new WindowsFileCatalog()); string? error = null;
        using var presenter = new WorkspacePresenter(context); presenter.ShowWorkspace();
        context.ReportStatus = message => error = message;
        var window = presenter.Windows.Single(); var input = Find<TextBox>(window, "QuickTaskInput");
        var add = Find<Button>(window, "QuickTaskAdd");
        input.Text = "earlier failed fixture"; Click(add); await Until(() => error is not null);
        input.Text = "later successful fixture"; Click(add); await Until(() => service.State.Tasks.Length == 1);
        await Until(() => string.IsNullOrEmpty(input.Text));
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        var tasks = (await opened.Repository.LoadAsync()).Tasks;
        Assert.Equal(2, tasks.Length);
        Assert.Single(tasks, t => t.Title == "earlier failed fixture");
        Assert.Single(tasks, t => t.Title == "later successful fixture");
        await presenter.FlushAsync(); Assert.Equal(2, (await opened.Repository.LoadAsync()).Tasks.Length);
    }


    [AvaloniaFact]
    public async Task QuickCapture_ListDeletionCannotInvalidateAnUnsavedSubmittedDestination()
    {
        var opened = await Open(); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository);
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var list = new TaskList(Guid.NewGuid(), "deletion fixture"); await service.SaveListAsync(list);
        var context = new UiContext(service, new WindowsFileCatalog()); string? error = null;
        using var presenter = new WorkspacePresenter(context); presenter.ShowWorkspace();
        context.ReportStatus = message => error = message;
        var window = presenter.Windows.Single(); window.UpdateLayout();
        Find<ComboBox>(window, "TaskView").SelectedIndex = 6;
        repo.FailNext = true;
        Find<TextBox>(window, "QuickTaskInput").Text = "pending list fixture";
        Click(Find<Button>(window, "QuickTaskAdd")); await Until(() => error is not null);
        Find<Expander>(window, "TaskFilters").IsExpanded = true; window.UpdateLayout();
        Click(Find<Button>(window, "TaskLists"));
        await Until(() => window.OwnedWindows.Any(w => w.Title == "DeskPilot · 管理清单"));
        var manage = window.OwnedWindows.Single(w => w.Title == "DeskPilot · 管理清单"); manage.UpdateLayout();
        Button Delete() => manage.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "删除"));
        async Task ConfirmDelete()
        {
            Click(Delete());
            await Until(() => manage.OwnedWindows.Any(w => w.Title == "DeskPilot · 删除清单"));
            var confirm = manage.OwnedWindows.Single(w => w.Title == "DeskPilot · 删除清单"); confirm.UpdateLayout();
            Click(confirm.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "确认")));
        }
        error = null; repo.FailNext = true; await ConfirmDelete(); await Until(() => error is not null);
        Assert.Contains(service.State.Document.Lists, l => l.Id == list.Id);
        Assert.Empty((await opened.Repository.LoadAsync()).Tasks);
        await ConfirmDelete(); await Until(() => service.State.Document.Lists.All(l => l.Id != list.Id));
        var task = Assert.Single((await opened.Repository.LoadAsync()).Tasks);
        Assert.Equal("pending list fixture", task.Title); Assert.Null(task.ListId);
        manage.Close();
        await presenter.SwitchModeAsync(WorkspaceMode.Floating);
        Assert.Single((await opened.Repository.LoadAsync()).Tasks);
    }

    [AvaloniaFact]
    public async Task PinnedNote_ShortcutDoesNotCreateAnInvisibleUnselectedNote()
    {
        var opened = await Open(); using var service = opened.Service;
        var note = new StickyNote(Guid.NewGuid(), "pinned fixture", "keep", "sand", DateTimeOffset.UtcNow);
        await service.SaveNoteAsync(note);
        var state = service.State.ActiveProfile.Widgets.First(w => w.Kind == WidgetKind.Notes) with { Id = Guid.NewGuid(), NoteId = note.Id };
        var window = new WidgetWindow(new(service, new WindowsFileCatalog()), service.State.ActiveProfile.Id, state);
        window.Show(); window.UpdateLayout();
        try
        {
            Find<TextBox>(window, "NoteTextInput").Focus();
            Shortcut(window, Key.N, RawInputModifiers.Control | RawInputModifiers.Shift);
            await Task.Delay(150);
            Assert.Single((await opened.Repository.LoadAsync()).Document.Notes);
            Assert.Equal("keep", Find<TextBox>(window, "NoteTextInput").Text);
        }
        finally { window.CloseForTransition(); }
    }

    [AvaloniaFact]
    public async Task HiddenComponents_DoNotConsumeShortcutsOrCreateData()
    {
        var opened = await Open(); using var service = opened.Service;
        var profile = service.State.ActiveProfile;
        await service.SaveProfileAsync(profile with { Widgets = profile.Widgets.Select(w =>
            w.Kind is WidgetKind.Notes or WidgetKind.Todo ? w with { IsVisible = false } : w).ToArray() });
        using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
        presenter.ShowWorkspace(); var window = presenter.Windows.Single(); window.UpdateLayout();
        var search = Find<TextBox>(window, "FileSearch"); search.Focus();
        Shortcut(window, Key.T, RawInputModifiers.Control | RawInputModifiers.Shift);
        Shortcut(window, Key.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Task.Delay(80);
        Assert.True(search.IsFocused); Assert.Single(presenter.Windows);
        var persisted = await opened.Repository.LoadAsync();
        Assert.Empty(persisted.Tasks); Assert.Empty(persisted.Document.Notes);
        Assert.All(persisted.ActiveProfile.Widgets.Where(w => w.Kind is WidgetKind.Notes or WidgetKind.Todo), w => Assert.False(w.IsVisible));
    }

    [AvaloniaFact]
    public async Task CompactNotes_KeepWritingSpaceAndOptionsReachable()
    {
        var opened = await Open(); using var service = opened.Service;
        var notes = new DeskPilot.Desktop.Widgets.NotesWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = notes, Width = 176, Height = 346 }; window.Show(); window.UpdateLayout();
        try
        {
            Click(Find<Button>(window, "NoteCreate")); await Until(() => service.State.Document.Notes.Length == 1); window.UpdateLayout();
            var editor = Find<TextBox>(window, "NoteTextInput");
            await Until(() => editor.IsEffectivelyVisible && editor.IsFocused); window.UpdateLayout();
            Assert.True(editor.Bounds.Height >= 128, $"editor={editor.Bounds}");
            Assert.True(editor.IsEffectivelyVisible);
            var options = Find<Expander>(window, "NoteOptions");
            Assert.False(options.IsExpanded);
            editor.Text = "compact editor fixture";
            await notes.FlushAsync();
            Assert.Equal("compact editor fixture", Assert.Single((await opened.Repository.LoadAsync()).Document.Notes).Text);
            options.IsExpanded = true; window.UpdateLayout();
            var scroll = Find<ScrollViewer>(window, "NoteContentScroll");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.Offset = new Vector(0, scroll.Extent.Height); window.UpdateLayout();
            var delete = Find<Button>(window, "NoteDelete");
            var top = delete.TranslatePoint(default, scroll)!.Value;
            Assert.True(top.Y + delete.Bounds.Height > 0 && top.Y < scroll.Bounds.Height, "Expanded note actions remain reachable.");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoteCreation_FlushWaitsAndPreservesEditsMadeWhileSaving(bool editWhileCreating)
    {
        var opened = await Open(); var original = new StickyNote(Guid.NewGuid(), "old fixture", "original", "sand", DateTimeOffset.UtcNow);
        await opened.Service.SaveNoteAsync(original); opened.Service.Dispose();
        var repo = new ControlledRepository(opened.Repository) { DelayNoteCreation = true };
        using var service = new WorkbenchService(repo, new SystemClock()); await service.InitializeAsync();
        var notes = new DeskPilot.Desktop.Widgets.NotesWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = notes, Width = 360, Height = 500 }; window.Show(); window.UpdateLayout();
        Task? flush = null;
        try
        {
            Click(Find<Button>(window, "NoteAdd"));
            await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (editWhileCreating) Find<TextBox>(window, "NoteTextInput").Text = "late original edit";
            flush = notes.FlushAsync(); Assert.False(flush.IsCompleted);
            repo.Continue.TrySetResult(); await flush.WaitAsync(TimeSpan.FromSeconds(5));
            var persisted = await opened.Repository.LoadAsync();
            Assert.Equal(2, persisted.Document.Notes.Length);
            Assert.Equal(editWhileCreating ? "late original edit" : "original", persisted.Document.Notes.Single(n => n.Id == original.Id).Text);
            await Until(() => Find<TextBox>(window, "NoteTextInput").Text == "");
        }
        finally { repo.Continue.TrySetResult(); if (flush is not null) await flush.WaitAsync(TimeSpan.FromSeconds(5)); window.Close(); }
    }

    [AvaloniaFact]
    public async Task LastHiddenNote_RemainsReachableFromEmptyState()
    {
        var opened = await Open(); using var service = opened.Service;
        await service.SaveNoteAsync(new(Guid.NewGuid(), "hidden fixture", "keep original content", "sand", DateTimeOffset.UtcNow));
        var notes = new DeskPilot.Desktop.Widgets.NotesWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = notes, Width = 360, Height = 500 }; window.Show(); window.UpdateLayout();
        try
        {
            Find<Expander>(window, "NoteOptions").IsExpanded = true;
            window.UpdateLayout();
            Click(Find<Button>(window, "NoteHide"));
            await Until(() => service.State.Document.Notes.All(n => n.IsHidden));
            await Until(() => Find<StackPanel>(window, "NoteEmpty").IsEffectivelyVisible); window.UpdateLayout();
            var options = Find<Expander>(window, "NoteOptions"); Assert.True(options.IsEffectivelyVisible);
            options.IsExpanded = true; window.UpdateLayout();
            var show = Find<CheckBox>(window, "NoteShowHidden"); Assert.True(show.IsEffectivelyVisible);
            show.IsChecked = true;
            await Until(() => Find<TextBox>(window, "NoteTextInput").IsEffectivelyVisible);
            Assert.Equal("keep original content", Find<TextBox>(window, "NoteTextInput").Text);
            Click(Find<Button>(window, "NoteHide"));
            await Until(() => service.State.Document.Notes.All(n => !n.IsHidden));
            Assert.Equal("keep original content", Assert.Single((await opened.Repository.LoadAsync()).Document.Notes).Text);
        }
        finally { window.Close(); }
    }

    private sealed class ControlledRepository(IWorkbenchRepository inner) : IWorkbenchRepository
    {
        public bool Delay { get; init; }
        public bool DelayNoteCreation { get; init; }
        public bool FailNext { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default)
        {
            if (DelayNoteCreation && state.Document.Notes.Length == 2 && !Entered.Task.IsCompleted)
            { Entered.TrySetResult(); await Continue.Task.WaitAsync(cancellationToken); }
            if (state.Tasks.Length > 0)
            {
                if (FailNext) { FailNext = false; throw new IOException("save failure fixture"); }
                if (Delay && !Entered.Task.IsCompleted) { Entered.TrySetResult(); await Continue.Task.WaitAsync(cancellationToken); }
            }
            await inner.SaveAsync(state, cancellationToken);
        }
        public Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);
        public Task BackupAsync(string path, CancellationToken cancellationToken = default) => inner.BackupAsync(path, cancellationToken);
        public Task RestoreAsync(string path, CancellationToken cancellationToken = default) => inner.RestoreAsync(path, cancellationToken);
        public Task ExportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ExportConfigurationAsync(path, cancellationToken);
        public Task ImportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ImportConfigurationAsync(path, cancellationToken);
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
