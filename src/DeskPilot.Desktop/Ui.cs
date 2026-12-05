using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Automation;

namespace DeskPilot.Desktop;

internal static class Ui
{
    public static TextBlock Text(string text, string? style = null, double? size = null)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (style is not null)
            t.Classes.Add(style);
        if (size.HasValue)
            t.FontSize = size.Value;
        return t;
    }
    public static Button Button(string text, Func<Task> action, string? style = null)
    {
        var b = new Button { Content = text };
        if (style is not null)
            b.Classes.Add(style);
        AutomationProperties.SetName(b, text);
        b.Click += async (_, _) => await action();
        return b;
    }
    public static Button IconButton(string label, string icon, Func<Task> action)
    {
        var button = Button("", action, "windowCommand");
        button.Content = new PathIcon { Data = (Geometry)Avalonia.Application.Current!.FindResource(icon)!, Width = 14, Height = 14 };
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }
    public static Button Action(string text, Action action, string? style = null) => Button(text, () => { action(); return Task.CompletedTask; }, style);
    public static StackPanel Stack(params Control[] children)
    {
        var s = new StackPanel { Spacing = 9 };
        foreach (var c in children)
            s.Children.Add(c);
        return s;
    }
    public static WrapPanel Row(params Control[] children)
    {
        var s = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children)
        {
            c.Margin = new Thickness(0, 0, 6, 6);
            s.Children.Add(c);
        }
        return s;
    }
    public static Border Panel(Control content)
    {
        var b = new Border { Child = content };
        b.Classes.Add("panel");
        return b;
    }
    public static TextBox Input(string placeholder, string? text = null) => new() { Watermark = placeholder, Text = text };
    public static Control Label(string label, Control input) => Stack(Text(label, "muted"), input);
    public static ScrollViewer Scroll(Control content) => new() { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    public static T Named<T>(T control, string id) where T : Control
    {
        control.Name = id;
        AutomationProperties.SetAutomationId(control, id);
        return control;
    }
}
