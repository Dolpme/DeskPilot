using System.Runtime.InteropServices;

namespace DeskPilot.Windows;

public static class WindowVisuals
{
    public static bool RoundWindow(nint window, double radius, bool square = false)
    {
        if (!NativeLayer.IsWindow(window) || !double.IsFinite(radius) || radius < 0) return false;
        if (square || radius==0) return SetWindowRgn(window,0,true)!=0;
        if (!NativeLayer.GetWindowRect(window,out var rect)) return false;
        var diameter=(int)Math.Clamp(Math.Ceiling(radius*2),1,1000);
        var region=CreateRoundRectRgn(0,0,rect.Right-rect.Left+1,rect.Bottom-rect.Top+1,diameter,diameter);
        if(region==0) return false;
        // SetWindowRgn owns the region after success. Delete only on failure.
        if(SetWindowRgn(window,region,true)!=0) return true;
        DeleteObject(region); return false;
    }
    [DllImport("gdi32.dll")]private static extern nint CreateRoundRectRgn(int left,int top,int right,int bottom,int ellipseWidth,int ellipseHeight);
    [DllImport("user32.dll")]private static extern int SetWindowRgn(nint window,nint region,[MarshalAs(UnmanagedType.Bool)]bool redraw);
    [DllImport("gdi32.dll")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool DeleteObject(nint value);
}
