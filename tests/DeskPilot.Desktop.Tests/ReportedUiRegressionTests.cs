using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DeskPilot.Application.Services;
using DeskPilot.Application.Abstractions;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Views;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class ReportedUiRegressionTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HiddenOrMissingComponents_HaveRecoveryAndPersistWithoutResettingOtherProfiles(bool missing)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotEmptyUi", Guid.NewGuid().ToString("N"));
        try
        {
            var db = new SqliteDatabase(Path.Combine(directory, "test.db")); await db.InitializeAsync();
            using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync();
            var profile = service.State.ActiveProfile;
            var others = service.State.Document.Profiles.Where(p => p.Id != profile.Id).ToArray();
            var hidden = profile.Widgets.Select(w => w with { IsVisible = false }).ToArray();
            await service.SaveProfileAsync(profile with { Widgets = missing ? [] : hidden });
            using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
            presenter.ShowWorkspace();
            var window = presenter.Windows.Single(); window.UpdateLayout();
            var empty = window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "EmptyWorkspace");
            Assert.True(empty.IsEffectivelyVisible);
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RestoreWorkspaceComponents")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 100 && service.State.ActiveProfile.Widgets.All(w => !w.IsVisible); i++) await Task.Delay(10);
            if (missing) for (var i = 0; i < 100 && service.State.ActiveProfile.Widgets.Length == 0; i++) await Task.Delay(10);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            Assert.False(empty.IsVisible);
            var restored = service.State.ActiveProfile.Widgets;
            Assert.Equal(5, restored.Length); Assert.All(restored, w => Assert.True(w.IsVisible));
            if (missing) Assert.Equal(5, restored.Select(w => (w.X, w.Y)).Distinct().Count());
            if (!missing) Assert.Equal(profile.Widgets, restored);
            await service.RestorePrimaryWidgetsAsync(profile.Id);
            Assert.Equal(restored, service.State.ActiveProfile.Widgets);
            Assert.Equal(others, service.State.Document.Profiles.Where(p => p.Id != profile.Id));
            Assert.Equal(restored, (await new SqliteWorkbenchRepository(db).LoadAsync()).ActiveProfile.Widgets);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task EmptyFloatingDesktop_OpensManagerOnceInsteadOfDisappearing()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotEmptyFloating", Guid.NewGuid().ToString("N"));
        try
        {
            var db = new SqliteDatabase(Path.Combine(directory, "test.db")); await db.InitializeAsync();
            using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync();
            await service.SaveProfileAsync(service.State.ActiveProfile with { Widgets = [], Mode = DeskPilot.Core.Workspaces.WorkspaceMode.Floating });
            using var presenter = new WorkspacePresenter(new(service, new WindowsFileCatalog()));
            presenter.ShowWorkspace();
            var manager = Assert.Single(presenter.Windows);
            Assert.True(manager.IsVisible);
            Assert.Contains(manager.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "恢复基础组件显示"));
            manager.Close();
            await service.SaveProfileAsync(service.State.ActiveProfile with { Theme = "light" });
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            Assert.Empty(presenter.Windows);
            presenter.ShowWorkspace();
            var secondManager = Assert.Single(presenter.Windows);
            Assert.True(secondManager.IsVisible);
            secondManager.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "恢复基础组件显示"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && presenter.Windows.OfType<WidgetWindow>().Count() != 5; i++) await Task.Delay(10);
            Assert.Equal(5, presenter.Windows.OfType<WidgetWindow>().Count());
            secondManager.Close();
            await service.SaveProfileAsync(service.State.ActiveProfile with { Widgets = service.State.ActiveProfile.Widgets.Select(w => w with { IsVisible = false }).ToArray() });
            for (var i = 0; i < 200 && (presenter.Windows.Count != 1 || presenter.Windows[0] is WidgetWindow); i++) await Task.Delay(10);
            Assert.True(Assert.Single(presenter.Windows).IsVisible);
            Assert.IsNotType<WidgetWindow>(presenter.Windows[0]);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [AvaloniaTheory]
    [InlineData(1280, 820)]
    [InlineData(1000, 650)]
    public void EverySettingsPage_ResetsScrollAndKeepsHeadingVisible(int width, int height)
    {
        var surface = new SettingsSurface();
        foreach (var name in new[] { "AppearanceContent", "SystemContent", "DataContent", "AboutContent" })
            surface.FindControl<Border>(name)!.Child = new Border { Height = 1500 };
        var window = new Window { Width = width, Height = height, Content = surface };
        window.Show();
        try
        {
            var scroll = surface.GetVisualDescendants().OfType<ScrollViewer>().Single();
            for (var page = 0; page < 6; page++)
            {
                surface.SelectPage(0); window.UpdateLayout();
                scroll.Offset = new Vector(0, 180); window.UpdateLayout();
                Assert.True(scroll.Offset.Y > 0);
                surface.SelectPage(page); window.UpdateLayout();
                Assert.Equal(0, scroll.Offset.Y);
                var title = surface.FindControl<TextBlock>("SettingsPageTitle")!;
                Assert.InRange(title.TranslatePoint(default, scroll)!.Value.Y, 0, scroll.Viewport.Height);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(440)]
    [InlineData(1000)]
    public async Task CategoryNavigation_HasSeparateControlsAndNeverOverlaysLabels(int width)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotReportedUi", Guid.NewGuid().ToString("N"));
        try
        {
            var database = new SqliteDatabase(Path.Combine(directory, "test.db")); await database.InitializeAsync();
            using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock()); await service.InitializeAsync();
            var widget = new FileWidget(new(service, new WindowsFileCatalog()));
            var window = new Window { Width = width, Height = 700, Content = widget }; window.Show();
            try
            {
                window.UpdateLayout();
                var scroll = widget.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "CategoryScroll");
                Assert.Equal(ScrollBarVisibility.Hidden, scroll.HorizontalScrollBarVisibility);
                var next = widget.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "NextCategory");
                Assert.True(next.IsEffectivelyVisible && next.IsEnabled);
                Assert.True(next.Bounds.Width >= 32);
                var before = scroll.Offset.X;
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
                Assert.True(scroll.Offset.X > before);
                var rail = widget.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "CategoryNavigation");
                Assert.Equal(service.State.Zones.Length + 1, rail.Children.Count);
                foreach (var button in rail.Children.OfType<Button>())
                {
                    Assert.True(button.Bounds.Height >= 36);
                    Assert.All(button.GetVisualDescendants().OfType<TextBlock>(), text =>
                    {
                        var top = text.TranslatePoint(default, button)!.Value.Y;
                        Assert.True(top >= 0 && top + text.Bounds.Height <= button.Bounds.Height + 1);
                    });
                }
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
