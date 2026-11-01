namespace DeskPilot.Core.Workspaces;

public sealed record DisplayArea(string Id, double X, double Y, double Width, double Height, double Scaling, bool IsPrimary = false);
public static class DisplayLayout
{
    public static WidgetState Recover(WidgetState widget, IReadOnlyList<DisplayArea> displays)
    {
        if (displays.Count == 0)
            return widget;
        var display = displays.FirstOrDefault(d => d.Id == widget.DisplayId)
            ?? displays.FirstOrDefault(d => widget.X >= d.X && widget.X < d.X + d.Width && widget.Y >= d.Y && widget.Y < d.Y + d.Height)
            ?? displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
        var width = Math.Clamp(widget.Width, 200, Math.Max(200, display.Width / display.Scaling));
        var height = Math.Clamp(widget.Height, 100, Math.Max(100, display.Height / display.Scaling));
        return widget with
        {
            X = Math.Clamp(widget.X, display.X, Math.Max(display.X, display.X + display.Width - width * display.Scaling)),
            Y = Math.Clamp(widget.Y, display.Y, Math.Max(display.Y, display.Y + display.Height - height * display.Scaling)),
            Width = width,
            Height = height,
            DisplayId = display.Id
        };
    }
}
