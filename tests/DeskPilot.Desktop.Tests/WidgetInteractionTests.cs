using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Xunit;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Application.Services;
using DeskPilot.Application.Abstractions;
using DeskPilot.Windows;

[assembly: AvaloniaTestApplication(typeof(DeskPilot.Desktop.Tests.TestAppBuilder))]
namespace DeskPilot.Desktop.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia();
}
public sealed class WidgetInteractionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    [AvaloniaFact]
    public async Task QuickAdd_UsesRealServiceAndRendersPersistedTask()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var widget = new TaskWidget(new(service, new WindowsFileCatalog()));
        var window = new Window { Content = widget, Width = 400, Height = 520 };
        window.Show();
        try
        {
            var input = widget.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "QuickTaskInput");
            Assert.NotNull(input);
            input.Text = "通过实际按钮添加";
            var button = widget.GetVisualDescendants().OfType<Button>().FirstOrDefault(t => t.Name == "QuickTaskAdd");
            Assert.NotNull(button);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 100 && service.State.Tasks.Length == 0; i++)
                await Task.Delay(20);
            Assert.Equal("通过实际按钮添加", Assert.Single(service.State.Tasks).Title);
            for (var i = 0; i < 30 && !widget.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "通过实际按钮添加"); i++)
                await Task.Delay(20);
            Assert.Contains(widget.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "通过实际按钮添加");
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task CleanDuplicateNoteEditor_DoesNotOverwriteSavedEdit()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "ui.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var note = new DeskPilot.Core.Workspaces.StickyNote(Guid.NewGuid(), "便签", "初始", "sand", DateTimeOffset.UtcNow);
        await service.SaveNoteAsync(note);
        var context = new UiContext(service, new WindowsFileCatalog());
        var first = new NotesWidget(context, note.Id);
        var second = new NotesWidget(context, note.Id);
        var window = new Window { Content = new StackPanel { Children = { first, second } }, Width = 500, Height = 800 };
        window.Show();
        try
        {
            first.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteTextInput").Text = "新编辑";
            await first.FlushAsync();
            await second.FlushAsync();
            Assert.Equal("新编辑", Assert.Single(service.State.Document.Notes).Text);
        }
        finally { window.Close(); }
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
