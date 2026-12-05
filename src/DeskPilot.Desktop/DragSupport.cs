using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace DeskPilot.Desktop;

internal static class DragSupport
{
    public static void Enable(Control source, Func<string> text)
    {
        Point? start = null;
        var dragging = false;
        // Buttons handle pointer presses before ordinary bubbling subscribers run.
        // Observe handled events as well so file and Dock buttons can start a drag.
        source.AddHandler(InputElement.PointerPressedEvent, (_, e) => { if (e.GetCurrentPoint(source).Properties.IsLeftButtonPressed) start = e.GetPosition(source); }, RoutingStrategies.Bubble, handledEventsToo: true);
        source.AddHandler(InputElement.PointerReleasedEvent, (_, _) => start = null, RoutingStrategies.Bubble, handledEventsToo: true);
        source.AddHandler(InputElement.PointerMovedEvent, async (_, e) =>
        {
            if (dragging || start is not Point initial || !e.GetCurrentPoint(source).Properties.IsLeftButtonPressed)
                return;
            var delta = e.GetPosition(source) - initial;
            if (delta.X * delta.X + delta.Y * delta.Y < 64)
                return;
            dragging = true;
            start = null;
            try
            {
                using var data = new DataTransfer();
                data.Add(DataTransferItem.CreateText(text()));
                await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Link);
            }
            finally { dragging = false; }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }
}
