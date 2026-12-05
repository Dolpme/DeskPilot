using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class SettingsIntegrationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotSettingsIntegration", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_directory, "settings.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync(); return service;
    }
    private static T Find<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "Settings operation did not complete.");
    }
    private static async Task Apply(Window dialog)
    {
        var apply = Find<Button>(dialog, "SettingsApply"); Click(apply);
        await Until(() => apply.IsEnabled);
        Assert.Equal("设置已保存。", Find<TextBlock>(dialog, "SettingsFeedback").Text);
        await Task.Delay(80); // Drain the queued Presenter reconciliation after persistence.
    }
    [AvaloniaFact]
    public async Task SettingsViewChange_SurvivesReconciliationAndDatabaseReopen()
    {
        using var service = await Open();
        var context = new UiContext(service, new EmptyCatalog()); using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace(); var owner = presenter.Windows.Single(); owner.UpdateLayout();
        var open = context.OpenSettings!(); await Until(() => owner.OwnedWindows.Count == 1);
        var dialog = owner.OwnedWindows.Single(); dialog.UpdateLayout();
        try
        {
            Find<ComboBox>(dialog, "SettingsFileView").SelectedIndex = 1;
            await Apply(dialog);
            Assert.Equal("tabs", service.State.ActiveProfile.FileView!.Mode);
            Assert.Equal(1, Find<ComboBox>(owner, "PresentationMode").SelectedIndex);
            await presenter.FlushAsync();
            using var reopened = await Open(); Assert.Equal("tabs", reopened.State.ActiveProfile.FileView!.Mode);
        }
        finally { dialog.Close(); await open; await presenter.FlushAsync(); }
    }
    [AvaloniaTheory]
    [InlineData(WindowLayer.Normal)]
    [InlineData(WindowLayer.DesktopEmbedded)]
    public async Task LayerSelection_CanReturnToInitialValueWithinOneDialog(WindowLayer initial)
    {
        using var service = await Open(); var p = service.State.ActiveProfile;
        await service.SaveProfileAsync(p with { Widgets = p.Widgets.Select(w => w with { Layer = initial }).ToArray() });
        var context = new UiContext(service, new EmptyCatalog()); using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace(); var owner = presenter.Windows.Single(); owner.UpdateLayout();
        var open = context.OpenSettings!(); await Until(() => owner.OwnedWindows.Count == 1);
        var dialog = owner.OwnedWindows.Single(); dialog.UpdateLayout();
        try
        {
            var selection = Find<ComboBox>(dialog, "SettingsWindowLayer");
            selection.SelectedIndex = initial == WindowLayer.Normal ? 0 : 1;
            await Apply(dialog);
            Assert.All(service.State.ActiveProfile.Widgets, w => Assert.NotEqual(initial, w.Layer));
            selection.SelectedIndex = initial == WindowLayer.Normal ? 1 : 0;
            await Apply(dialog);
            using var reopened = await Open(); Assert.All(reopened.State.ActiveProfile.Widgets, w => Assert.Equal(initial, w.Layer));
        }
        finally { dialog.Close(); await open; await presenter.FlushAsync(); }
    }
    [AvaloniaFact]
    public async Task RestoreDefaults_ThenApplyAgain_KeepsRecoveredCategoryVisible()
    {
        using var service = await Open(); var missing = DefaultFileCategories.ZoneId("图像");
        await service.DeleteZoneAsync(missing);
        var context = new UiContext(service, new EmptyCatalog()); using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace(); var owner = presenter.Windows.Single(); owner.UpdateLayout();
        var open = context.OpenSettings!(); await Until(() => owner.OwnedWindows.Count == 1);
        var dialog = owner.OwnedWindows.Single(); dialog.UpdateLayout();
        try
        {
            Click(Find<Button>(dialog, "RuleReset")); await Apply(dialog);
            Assert.Contains(missing, service.State.ActiveProfile.ZoneIds);
            Assert.Contains(dialog.GetVisualDescendants().OfType<CheckBox>(), c => Equals(c.Content, "图像") && c.IsChecked == true);
            await Apply(dialog);
            using var reopened = await Open(); Assert.Contains(missing, reopened.State.ActiveProfile.ZoneIds);
            Assert.Contains(reopened.State.Zones, z => z.Id == missing);
        }
        finally { dialog.Close(); await open; await presenter.FlushAsync(); }
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_DisablesEditingAndPreventsReentry_ThenRestoresControls(bool fail)
    {
        var db = new SqliteDatabase(Path.Combine(_directory, "settings.db")); await db.InitializeAsync();
        var repository = new BlockingRepository(new SqliteWorkbenchRepository(db));
        using var service = new WorkbenchService(repository, new SystemClock()); await service.InitializeAsync();
        var context = new UiContext(service, new EmptyCatalog()); using var presenter = new WorkspacePresenter(context);
        presenter.ShowWorkspace(); var owner = presenter.Windows.Single(); owner.UpdateLayout();
        var open = context.OpenSettings!(); await Until(() => owner.OwnedWindows.Count == 1);
        var dialog = owner.OwnedWindows.Single(); dialog.UpdateLayout();
        try
        {
            var layer = Find<ComboBox>(dialog, "SettingsWindowLayer"); layer.SelectedIndex = 1;
            var apply = Find<Button>(dialog, "SettingsApply");
            repository.BlockNext = true; repository.Fail = fail;
            Click(apply); await repository.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(layer.IsEffectivelyEnabled);
            Assert.False(Find<Button>(dialog, "RuleReset").IsEffectivelyEnabled);
            Assert.False(Find<Button>(dialog, "SettingsCancel").IsEffectivelyEnabled);
            var saves = repository.Saves; Click(apply); Assert.Equal(saves, repository.Saves);
            repository.Release.TrySetResult(); await Until(() => apply.IsEnabled);
            Assert.True(layer.IsEffectivelyEnabled);
            Assert.True(Find<Button>(dialog, "RuleReset").IsEffectivelyEnabled);
            if (fail) Assert.Contains("Controlled persistence failure", Find<TextBlock>(dialog, "SettingsFeedback").Text);
            else
            {
                using var reopened = await Open();
                Assert.All(reopened.State.ActiveProfile.Widgets, w => Assert.Equal(WindowLayer.Normal, w.Layer));
            }
        }
        finally { repository.Release.TrySetResult(); dialog.Close(); await open; await presenter.FlushAsync(); }
    }
    private sealed class BlockingRepository(IWorkbenchRepository inner) : IWorkbenchRepository
    {
        public bool BlockNext { get; set; }
        public bool Fail { get; set; }
        public int Saves { get; private set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);
        public async Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default)
        {
            Saves++;
            if (BlockNext)
            {
                BlockNext = false; Entered.TrySetResult(); await Release.Task.WaitAsync(cancellationToken);
                if (Fail) throw new IOException("Controlled persistence failure");
            }
            await inner.SaveAsync(state, cancellationToken);
        }
        public Task BackupAsync(string destination, CancellationToken cancellationToken = default) => inner.BackupAsync(destination, cancellationToken);
        public Task RestoreAsync(string source, CancellationToken cancellationToken = default) => inner.RestoreAsync(source, cancellationToken);
        public Task ExportConfigurationAsync(string destination, CancellationToken cancellationToken = default) => inner.ExportConfigurationAsync(destination, cancellationToken);
        public Task ImportConfigurationAsync(string source, CancellationToken cancellationToken = default) => inner.ImportConfigurationAsync(source, cancellationToken);
    }
    private sealed class EmptyCatalog : IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogResult([], []));
        public FileEntry Inspect(string path) => throw new NotSupportedException();
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
