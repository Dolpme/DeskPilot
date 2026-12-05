using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.ViewModels;

public static class FloatingLayoutViewModel
{
    public static WidgetState[] Arrange(WidgetState[] widgets, DisplayArea display)
    {
        const double margin = 20, gap = 16;
        var width = display.Width / display.Scaling;
        var height = display.Height / display.Scaling;
        var column = Math.Clamp(width * 0.2, 350, 380);
        var fileWidth = Math.Clamp(width * 0.3, 430, 640);
        var dockWidth = Math.Min(640, width - 2 * (margin + Math.Max(column, fileWidth) + gap));
        var edgeLayout = dockWidth >= 350 && height >= margin * 2 + 440 + gap + 300;
        var stackHeight = Math.Min(820, height - margin * 2);
        var calendarHeight = Math.Clamp((stackHeight - gap) * 0.56, 440, 480);
        var notesHeight = Math.Clamp(stackHeight - calendarHeight - gap, 300, 340);
        var fileHeight = Math.Clamp(stackHeight - gap - 300, 420, 560);
        var primary = widgets.Where(w => w.IsVisible && w.ZoneId is null && w.NoteId is null && w.Kind <= WidgetKind.AppDock)
            .GroupBy(w => w.Kind).ToDictionary(g => g.Key, g => g.First().Id);
        var cascade = 0;
        return widgets.Select(widget =>
        {
            // Hidden widgets do not consume desktop space or lose their saved geometry.
            if (!widget.IsVisible) return widget;
            var x = margin;
            var y = margin;
            var w = column;
            var h = 300d;
            if (edgeLayout && primary.TryGetValue(widget.Kind, out var id) && id == widget.Id)
            {
                switch (widget.Kind)
                {
                    case WidgetKind.Calendar:
                        h = calendarHeight;
                        break;
                    case WidgetKind.Notes:
                        y += calendarHeight + gap;
                        h = notesHeight;
                        break;
                    case WidgetKind.FileBrowser:
                        x = width - margin - fileWidth;
                        w = fileWidth;
                        h = fileHeight;
                        break;
                    case WidgetKind.Todo:
                        x = width - margin - column;
                        y += fileHeight + gap;
                        break;
                    case WidgetKind.AppDock:
                        w = dockWidth;
                        h = 120;
                        x = (width - w) / 2;
                        y = height - margin - h;
                        break;
                }
            }
            else
            {
                // Additional custom windows use the central corridor. Small displays
                // keep reachable staggered headers rather than shrinking controls.
                var availableWidth = edgeLayout ? width - margin * 2 - column - fileWidth - gap * 2 : width - margin * 2;
                w = Math.Min(widget.Kind == WidgetKind.FileBrowser ? 640 : 380, availableWidth);
                h = Math.Min(widget.Kind switch { WidgetKind.AppDock => 120, WidgetKind.Calendar => 460, _ => 520 }, height - margin * 2);
                x = (edgeLayout ? margin + column + gap : margin) + cascade * 28;
                y += cascade++ * 28;
            }
            return DisplayLayout.Recover(widget with
            {
                X = display.X + x * display.Scaling,
                Y = display.Y + y * display.Scaling,
                Width = w,
                Height = h,
                DisplayId = display.Id
            }, [display]);
        }).ToArray();
    }
}
