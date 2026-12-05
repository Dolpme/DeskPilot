using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace DeskPilot.Desktop;

internal static class Dialogs
{
    public static Window Form(string title, Control fields, Func<Task> save, out Button saveButton, string saveLabel = "保存", bool scrollFields = true)
    {
        var error = Ui.Text("", "muted");
        var window = new Window { Title = "DeskPilot · " + title, Width = 540, Height = 680, MinWidth = 420, MinHeight = 320, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var button = Ui.Button(saveLabel, async () => { try { await save(); window.Close(); } catch (Exception ex) { error.Text = ex.Message; } }, "primary");
        saveButton = button;
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(22), RowSpacing = 14 };
        root.Children.Add(Ui.Text(title, "heading"));
        var scroll = scrollFields ? Ui.Scroll(fields) : fields;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        var footer = Ui.Stack(error, Ui.Row(Ui.Action("取消", window.Close, "ghost"), button));
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        window.Content = root;
        return window;
    }
    public static async Task<bool> Confirm(UiContext context, string title, string message, Window? owner = null)
    {
        var yes = false;
        var window = Form(title, Ui.Text(message), () => { yes = true; return Task.CompletedTask; }, out _, "确认");
        window.Height = 300;
        await context.ShowDialog(window, owner);
        return yes;
    }
    public static async Task<string?> Prompt(UiContext context, string title, string placeholder, string? value = null, Window? owner = null)
    {
        string? result = null;
        var input = Ui.Input(placeholder, value);
        var window = Form(title, input, () => { ArgumentException.ThrowIfNullOrWhiteSpace(input.Text); result = input.Text.Trim(); return Task.CompletedTask; }, out _);
        window.Height = 260;
        window.Opened += (_, _) => input.Focus();
        await context.ShowDialog(window, owner);
        return result;
    }
}
