using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class ContentFlushTests
{
    // Models a component rebuilding sibling content while an earlier asynchronous flush resumes.
    private sealed class EditingControl(Func<Task> save) : UserControl, IFlushable
    {
        public Task FlushAsync() => save();
    }

    [AvaloniaFact]
    public async Task MainWindow_ContentFlushDrainsOriginalEditorsWhenVisualChildrenChangeDuringAwait()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotContentFlush", Guid.NewGuid().ToString("N"));
        try
        {
            var database = new SqliteDatabase(Path.Combine(directory, "flush.db")); await database.InitializeAsync();
            using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock()); await service.InitializeAsync();
            var context = new UiContext(service, new WindowsFileCatalog());
            using var presenter = new WorkspacePresenter(context);
            var window = new MainWindow(context, presenter);
            var secondSaved = false;
            var second = new EditingControl(() => { secondSaved = true; return Task.CompletedTask; });
            var panel = new StackPanel();
            panel.Children.Add(new EditingControl(async () => { await Task.Yield(); panel.Children.Remove(second); }));
            panel.Children.Add(second); window.Content = panel; window.Show(); window.UpdateLayout();
            try
            {
                await window.FlushContentAsync();
                Assert.True(secondSaved, "Every editor present when saving began must be drained even if its visual container changes.");
            }
            finally { window.CloseForTransition(); }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
