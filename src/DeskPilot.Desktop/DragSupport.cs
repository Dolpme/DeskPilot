using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace DeskPilot.Desktop;

internal static class DragSupport
{
    public static void Enable(Control source, Func<string> text)
    {
        Point? start = null;
        var dragging = false;
        source.PointerPressed += (_, e) => { if (e.GetCurrentPoint(source).Properties.IsLeftButtonPressed) start = e.GetPosition(source); };
        source.PointerReleased += (_, _) => start = null;
        source.PointerMoved += async (_, e) =>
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
        };
    }
}
