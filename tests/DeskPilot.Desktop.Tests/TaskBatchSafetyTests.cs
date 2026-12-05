using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class TaskBatchSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotBatchSafety", Guid.NewGuid().ToString("N"));
    private async Task<(WorkbenchService Service, SqliteWorkbenchRepository Repository, Guid A, Guid B, Guid List)> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "batch.db")); await db.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(db);
        var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        var list = Guid.NewGuid(); await service.SaveListAsync(new(list, "目标清单"));
        var a = await service.SaveTaskAsync(new("fixture A", Notes: "preserved task notes", Priority: TaskPriority.High, DueAt: DateTimeOffset.Now.AddDays(1), ReminderAt: DateTimeOffset.Now.AddHours(12), Tags: ["alpha"]));
        var b = await service.SaveTaskAsync(new("fixture B", DueAt: new DateTimeOffset(DateTime.Today.AddHours(18)), Tags: ["beta"]));
        return (service, repository, a, b, list);
    }
    private static T Find<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static Button Action(Control root, string label) => root.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "Expected batch workflow state did not arrive.");
    }
    private static void Select(Control root, string title)
    {
        var row = Find<StackPanel>(root, "TaskRows").Children.OfType<Border>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == title));
        Assert.Single(row.GetVisualDescendants().OfType<CheckBox>()).IsChecked = true;
    }
    private static Window Show(UiContext context)
    {
        var widget = new TaskWidget(context);
        var window = new Window { Content = widget, Width = 600, Height = 650 };
        context.CurrentOwner = () => window;
        window.Show(); window.UpdateLayout();
        Find<Expander>(window, "TaskFilters").IsExpanded = true; window.UpdateLayout();
        Click(Find<Button>(window, "TaskBatchToggle")); window.UpdateLayout();
        return window;
    }
    private static void Close(Window window)
    {
        foreach (var owned in window.OwnedWindows.ToArray()) owned.Close();
        window.Close();
    }
    [AvaloniaTheory]
    [InlineData("search")]
    [InlineData("tag")]
    [InlineData("view")]
    public async Task CompleteSelection_ExcludesTasksHiddenByLatestFilter(string filter)
    {
        var opened = await Open(); using var service = opened.Service;
        var window = Show(new(service, new EmptyCatalog()));
        try
        {
            Select(window, "fixture A"); Select(window, "fixture B");
            if (filter == "search") Find<TextBox>(window, "TaskSearch").Text = "fixture B";
            if (filter == "tag") Find<ComboBox>(window, "TaskTag").SelectedItem = "beta";
            if (filter == "view")
            {
                var view = Find<ComboBox>(window, "TaskView"); view.SelectedItem = view.Items.Cast<object>().Single(x => x.ToString() == "今日");
            }
            // Do not wait between the filter change and the action.
            Click(Action(window, "完成所选"));
            await Until(() => service.State.Tasks.Single(t => t.Id == opened.B).IsCompleted);
            Assert.False(service.State.Tasks.Single(t => t.Id == opened.A).IsCompleted);
            var persisted = await opened.Repository.LoadAsync();
            Assert.False(persisted.Tasks.Single(t => t.Id == opened.A).IsCompleted);
            Assert.True(persisted.Tasks.Single(t => t.Id == opened.B).IsCompleted);
        }
        finally { Close(window); }
    }
    [AvaloniaFact]
    public async Task DeleteConfirmationAndExecution_UseOnlyVisibleSelection()
    {
        var opened = await Open(); using var service = opened.Service;
        var window = Show(new(service, new EmptyCatalog()));
        try
        {
            Select(window, "fixture A");
            Find<TextBox>(window, "TaskSearch").Text = "fixture B";
            await Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);
            Select(window, "fixture B"); Click(Action(window, "删除所选"));
            await Until(() => window.OwnedWindows.Any(w => w.Title == "DeskPilot · 删除任务"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "DeskPilot · 删除任务"); dialog.UpdateLayout();
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "删除所选 1 项任务？完成历史会保留。");
            Click(Action(dialog, "确认"));
            await Until(() => service.State.Tasks.All(t => t.Id != opened.B));
            var persisted = await opened.Repository.LoadAsync();
            Assert.Equal(opened.A, Assert.Single(persisted.Tasks).Id);
        }
        finally { Close(window); }
    }
    [AvaloniaFact]
    public async Task MoveSelection_MovesEntireSnapshotWhenSourceRowsDisappear()
    {
        var opened = await Open(); using var service = opened.Service;
        var window = Show(new(service, new EmptyCatalog()));
        try
        {
            Select(window, "fixture A"); Select(window, "fixture B"); Click(Action(window, "移至清单"));
            await Until(() => window.OwnedWindows.Any(w => w.Title == "DeskPilot · 移动所选任务"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "DeskPilot · 移动所选任务"); dialog.UpdateLayout();
            Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>()).SelectedIndex = 1;
            Click(Action(dialog, "保存"));
            await Until(() => service.State.Tasks.All(t => t.ListId == opened.List));
            var persisted = await opened.Repository.LoadAsync(); Assert.Equal(2, persisted.Tasks.Length);
            Assert.All(persisted.Tasks, t => Assert.Equal(opened.List, t.ListId));
        }
        finally { Close(window); }
    }
    [Fact]
    public async Task BulkMove_PreservesOtherDataAndDoesNotResurrectDeletedIds()
    {
        var opened = await Open(); using var service = opened.Service;
        await service.SetCompletedAsync([opened.A]);
        var before = service.State;
        await Assert.ThrowsAsync<ArgumentException>(() => service.MoveTasksAsync([opened.A, opened.B], Guid.NewGuid()));
        Assert.Same(before, service.State);
        await service.MoveTasksAsync([opened.A, opened.B], opened.List);
        var persisted = await opened.Repository.LoadAsync();
        foreach (var original in before.Tasks)
        {
            var moved = persisted.Tasks.Single(t => t.Id == original.Id);
            Assert.Equal(opened.List, moved.ListId); Assert.Equal(original.Title, moved.Title);
            Assert.Equal(original.Notes, moved.Notes); Assert.Equal(original.DueAt, moved.DueAt);
            Assert.Equal(original.ReminderAt, moved.ReminderAt); Assert.Equal(original.Priority, moved.Priority);
            Assert.Equal(original.IsCompleted, moved.IsCompleted); Assert.Equal(original.CompletedAt, moved.CompletedAt); Assert.Equal(original.CreatedAt, moved.CreatedAt);
            Assert.Equal(before.Document.TaskDetails.Single(d => d.TaskId == original.Id).Tags, persisted.Document.TaskDetails.Single(d => d.TaskId == original.Id).Tags);
        }
        await service.DeleteTasksAsync([opened.A]);
        await service.MoveTasksAsync([opened.A, opened.B], null);
        Assert.Equal(opened.B, Assert.Single((await opened.Repository.LoadAsync()).Tasks).Id);
        Assert.Null(Assert.Single(service.State.Tasks).ListId);
    }
    [Fact]
    public async Task BulkMove_SaveFailureLeavesWholeBatchUnchangedAndRetrySucceeds()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "failure.db")); await db.InitializeAsync();
        var actual = new SqliteWorkbenchRepository(db); var repository = new FailingRepository(actual);
        using var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        var list = Guid.NewGuid(); await service.SaveListAsync(new(list, "目标"));
        var a = await service.SaveTaskAsync(new("failure fixture A")); var b = await service.SaveTaskAsync(new("failure fixture B"));
        var before = service.State; repository.FailNext = true;
        await Assert.ThrowsAsync<IOException>(() => service.MoveTasksAsync([a, b], list));
        Assert.Same(before, service.State); Assert.All((await actual.LoadAsync()).Tasks, t => Assert.Null(t.ListId));
        await service.MoveTasksAsync([a, b], list);
        Assert.All((await actual.LoadAsync()).Tasks, t => Assert.Equal(list, t.ListId));
    }
    private sealed class FailingRepository(IWorkbenchRepository inner) : IWorkbenchRepository
    {
        public bool FailNext { get; set; }
        public Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default)
        {
            if (FailNext) { FailNext = false; throw new IOException("Explicit batch persistence failure fixture"); }
            return inner.SaveAsync(state, cancellationToken);
        }
        public Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);
        public Task BackupAsync(string path, CancellationToken cancellationToken = default) => inner.BackupAsync(path, cancellationToken);
        public Task RestoreAsync(string path, CancellationToken cancellationToken = default) => inner.RestoreAsync(path, cancellationToken);
        public Task ExportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ExportConfigurationAsync(path, cancellationToken);
        public Task ImportConfigurationAsync(string path, CancellationToken cancellationToken = default) => inner.ImportConfigurationAsync(path, cancellationToken);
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
