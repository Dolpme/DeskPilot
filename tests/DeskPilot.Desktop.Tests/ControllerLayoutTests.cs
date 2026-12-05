using DeskPilot.Application.Abstractions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class ControllerLayoutTests
{
    [AvaloniaFact]
    public async Task CompactController_ClosingOnlyClosesManagementWindowAndCanReopen()
    {
        var directory=Path.Combine(Path.GetTempPath(),"DeskPilotController",Guid.NewGuid().ToString("N"));
        var db=new SqliteDatabase(Path.Combine(directory,"test.db"));await db.InitializeAsync();
        using var service=new WorkbenchService(new SqliteWorkbenchRepository(db),new SystemClock());await service.InitializeAsync();
        using var presenter=new WorkspacePresenter(new(service,new WindowsFileCatalog()));
        try
        {
            presenter.ShowWorkspace();
            await presenter.SwitchModeAsync(WorkspaceMode.Floating);
            Assert.DoesNotContain(presenter.Windows,w=>w.Name=="FloatingController");
            await presenter.OpenDesktopManagerAsync();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var controller=presenter.Windows.Single(w=>w.Name=="FloatingController");controller.UpdateLayout();
            Assert.InRange(controller.Bounds.Height,280,480);
            var components=presenter.Windows.OfType<WidgetWindow>().ToArray();
            Assert.NotEmpty(components);
            var states=service.State.ActiveProfile.Widgets;
            controller.Close();
            Assert.Equal(components,presenter.Windows.OfType<WidgetWindow>().ToArray());
            Assert.All(components,w=>Assert.True(w.IsVisible));
            Assert.Equal(states,service.State.ActiveProfile.Widgets);
            presenter.ShowWorkspace();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            Assert.DoesNotContain(presenter.Windows,w=>w.Name=="FloatingController");
            await presenter.OpenDesktopManagerAsync();
            Assert.Single(presenter.Windows,w=>w.Name=="FloatingController");
            Assert.Equal(components,presenter.Windows.OfType<WidgetWindow>().ToArray());
        }
        finally
        {
            presenter.Dispose();service.Dispose();
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
    }
}
