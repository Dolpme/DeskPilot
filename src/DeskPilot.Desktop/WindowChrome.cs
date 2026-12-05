using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace DeskPilot.Desktop;

internal static class WindowChrome
{
    public static void RoundNativeWindow(Window window, double radius)
    {
        void Apply()
        {
            if(window.TryGetPlatformHandle() is { } handle)
                DeskPilot.Windows.WindowVisuals.RoundWindow(handle.Handle,radius*window.RenderScaling,window.WindowState==WindowState.Maximized);
        }
        window.Opened+=(_,_)=>Apply(); window.SizeChanged+=(_,_)=>Apply(); window.PositionChanged+=(_,_)=>Apply();
        window.PropertyChanged+=(_,e)=>{if(e.Property==Window.WindowStateProperty)Apply();};
    }
    public static void ClipRounded(Border surface, double radius)
    {
        void Update() => surface.Clip = new RectangleGeometry { Rect = new Rect(surface.Bounds.Size), RadiusX = radius, RadiusY = radius };
        surface.SizeChanged += (_, _) => Update(); Update();
    }
    public static bool IsDragSurface(object? source, Control header)
    {
        if (source is not Visual visual) return false;
        var ancestry = visual.GetSelfAndVisualAncestors().ToArray();
        return ancestry.Contains(header) && !ancestry.TakeWhile(v => !ReferenceEquals(v, header))
            .Any(v => v is Button or ToggleButton or ComboBox or TextBox or Slider);
    }
    public static void EnableDragging(Window window, Control header, Func<bool>? locked = null)
    {
        PointerPressedEventArgs? pending = null;
        Point origin = default;
        header.PointerPressed += (_, e) =>
        {
            pending = null;
            if (locked?.Invoke() != true && e.GetCurrentPoint(header).Properties.IsLeftButtonPressed && IsDragSurface(e.Source, header))
            {
                pending = e;
                origin = e.GetPosition(window);
            }
        };
        header.PointerMoved += (_, e) =>
        {
            if (pending is null) return;
            if (locked?.Invoke() == true || !e.GetCurrentPoint(header).Properties.IsLeftButtonPressed)
            { pending = null; return; }
            var delta = e.GetPosition(window) - origin;
            if (delta.X * delta.X + delta.Y * delta.Y < 36) return;
            var press = pending;
            pending = null;
            window.BeginMoveDrag(press);
            e.Handled = true;
        };
        header.PointerReleased += (_, _) => pending = null;
        header.PointerCaptureLost += (_, _) => pending = null;
    }
}
