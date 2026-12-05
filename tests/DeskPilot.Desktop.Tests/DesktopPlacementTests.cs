using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

public sealed class DesktopPlacementTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotPlacement", Guid.NewGuid().ToString("N"));
    private async Task<(WorkbenchService Service, SqliteWorkbenchRepository Repository)> Open()
    {
        var database = new SqliteDatabase(Path.Combine(_directory, "placement.db"));
        await database.InitializeAsync();
        var repository = new SqliteWorkbenchRepository(database);
        var service = new WorkbenchService(repository, new SystemClock());
        await service.InitializeAsync();
        return (service, repository);
    }

    [AvaloniaFact]
    public async Task NewWorkspaces_RequestDesktopAttachmentAndLockWithoutChangingStartupMode()
    {
        var (service, _) = await Open();
        using (service)
        {
            Assert.All(service.State.Document.Profiles, p =>
            {
                Assert.Equal(WorkspaceMode.Unified, p.Mode);
                Assert.Equal(5, p.Widgets.Length);
                Assert.All(p.Widgets, w => { Assert.Equal(WindowLayer.DesktopEmbedded, w.Layer); Assert.True(w.IsLocked); });
            });
            // Optional real-launch fixture: app-owned SQLite only, never the user's database.
            var evidence = Environment.GetEnvironmentVariable("DESKPILOT_PLACEMENT_PREVIEW_DATA");
            if (!string.IsNullOrEmpty(evidence))
            {
                Directory.CreateDirectory(evidence);
                await service.SetModeAsync(WorkspaceMode.Floating);
                await service.BackupAsync(Path.Combine(evidence, "deskpilot.db"));
            }
        }
    }

    [AvaloniaFact]
    public async Task PinAndEdit_UseActualControllerButtonsAndFlushPendingNote()
    {
        var (service, repository) = await Open();
        using (service)
        {
            var profile = service.State.ActiveProfile;
            await service.SetWidgetPlacementAsync(profile.Id, WindowLayer.Normal, false);
            await service.SaveNoteAsync(new(Guid.NewGuid(), "布局便签", "旧内容", "sand", DateTimeOffset.UtcNow));
            using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
            presenter.ShowWorkspace();
            await presenter.SwitchModeAsync(WorkspaceMode.Floating);
            await presenter.OpenDesktopManagerAsync();
            var before = presenter.Windows.OfType<WidgetWindow>().ToDictionary(w => w.WidgetId);
            var editor = presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<TextBox>().Single(t => t.Name == "NoteTextInput");
            editor.Text = "固定前尚未自动保存";
            Button Find(string name) => presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<Button>().Single(b => b.Name == name);
            Find("FixDesktopLayout").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && service.State.ActiveProfile.Widgets.Any(w => w.Layer != WindowLayer.DesktopEmbedded || !w.IsLocked); i++) await Task.Delay(10);
            for (var i = 0; i < 200 && presenter.Windows.OfType<WidgetWindow>().Any(w => w.CanResize); i++) await Task.Delay(10);
            Assert.All(service.State.ActiveProfile.Widgets, w => { Assert.Equal(WindowLayer.DesktopEmbedded, w.Layer); Assert.True(w.IsLocked); });
            await presenter.FlushAsync();
            Assert.Equal("固定前尚未自动保存", Assert.Single((await repository.LoadAsync()).Document.Notes).Text);
            foreach (var window in presenter.Windows.OfType<WidgetWindow>())
            {
                Assert.Same(before[window.WidgetId], window);
                Assert.False(window.CanResize);
                Assert.False(window.LayerResult?.IsEmbedded); // Headless has no WindowsHost; never claims actual embedding.
            }
            var status = presenter.Windows.SelectMany(w => w.GetVisualDescendants()).OfType<TextBlock>().Single(t => t.Name == "DesktopPlacementStatus");
            Assert.Contains("0/5", status.Text);
            Find("EditDesktopLayout").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && service.State.ActiveProfile.Widgets.Any(w => w.Layer != WindowLayer.Normal || w.IsLocked); i++) await Task.Delay(10);
            for (var i = 0; i < 200 && presenter.Windows.OfType<WidgetWindow>().Any(w => !w.CanResize); i++) await Task.Delay(10);
            Assert.All(service.State.ActiveProfile.Widgets, w => { Assert.Equal(WindowLayer.Normal, w.Layer); Assert.False(w.IsLocked); });
            Assert.All(presenter.Windows.OfType<WidgetWindow>(), w => Assert.True(w.CanResize));
            await presenter.FlushAsync();
        }
    }

    [AvaloniaFact]
    public async Task Placement_RoundTripsAndPreservesOtherWorkspaceGeometryAndBusinessData()
    {
        var (service, repository) = await Open();
        using (service)
        {
            var profile = service.State.ActiveProfile;
            var other = service.State.Document.Profiles[1];
            var tasks = await service.SaveTaskAsync(new("不受布局影响"));
            var widgets = profile.Widgets;
            var memberships = service.State.Memberships;
            await service.SetWidgetPlacementAsync(profile.Id, WindowLayer.Normal, false);
            var reloaded = new WorkbenchService(repository, new SystemClock());
            using (reloaded)
            {
                await reloaded.InitializeAsync();
                Assert.All(reloaded.State.ActiveProfile.Widgets, w => { Assert.Equal(WindowLayer.Normal, w.Layer); Assert.False(w.IsLocked); });
                Assert.Equal(System.Text.Json.JsonSerializer.Serialize(other), System.Text.Json.JsonSerializer.Serialize(reloaded.State.Document.Profiles[1]));
                Assert.Equal(other.Widgets, reloaded.State.Document.Profiles[1].Widgets);
                Assert.Equal(widgets.Select(w => (w.Id, w.X, w.Y, w.Width, w.Height, w.IsVisible)), reloaded.State.ActiveProfile.Widgets.Select(w => (w.Id, w.X, w.Y, w.Width, w.Height, w.IsVisible)));
                Assert.Equal(tasks, Assert.Single(reloaded.State.Tasks).Id);
                Assert.Equal(memberships, reloaded.State.Memberships);
                await reloaded.SetWidgetPlacementAsync(profile.Id, WindowLayer.DesktopEmbedded, true);
                Assert.All((await repository.LoadAsync()).ActiveProfile.Widgets, w => { Assert.Equal(WindowLayer.DesktopEmbedded, w.Layer); Assert.True(w.IsLocked); });
                await Assert.ThrowsAsync<KeyNotFoundException>(() => reloaded.SetWidgetPlacementAsync(Guid.NewGuid(), WindowLayer.Normal, false));
                Assert.All(reloaded.State.ActiveProfile.Widgets, w => Assert.True(w.IsLocked));
            }
        }
    }

    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
