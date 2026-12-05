using System.Runtime.InteropServices;
using System.Text;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Windows;

public sealed record WindowLayerResult(bool IsEmbedded, string Message);

/// <summary>Explicit parent/child embedding; never treats HWND_BOTTOM as embedding.</summary>
public sealed class DesktopEmbeddedLayer(nint host) : IDisposable
{
    private nint _window, _oldParent, _oldStyle;
    public bool IsHostAvailable => NativeLayer.IsWindow(host);
    public static nint FindDesktopHost()
    {
        nint result=0;
        NativeLayer.EnumWindows((window,_)=>
        {
            var name=new StringBuilder(80); NativeLayer.GetClassName(window,name,name.Capacity);
            if(name.ToString() is "Progman" or "WorkerW" && NativeLayer.FindWindowEx(window,0,"SHELLDLL_DefView",null)!=0)
            {result=window;return false;}
            return true;
        },0);
        return result;
    }
    public WindowLayerResult Attach(nint window)
    {
        if(!NativeLayer.IsWindow(window) || !NativeLayer.IsWindow(host)) return new(false,"桌面宿主不可用，已使用普通悬浮窗口。");
        if(!NativeLayer.AreDpiAwarenessContextsEqual(NativeLayer.GetWindowDpiAwarenessContext(window),NativeLayer.GetWindowDpiAwarenessContext(host)))
            return new(false,"桌面与组件DPI上下文不兼容，已降级为普通悬浮，未改变进程DPI。");
        if(_window==window && NativeLayer.GetParent(window)==host) return new(true,"已固定到桌面");
        Dispose();
        _window=window; _oldParent=NativeLayer.GetParent(window); _oldStyle=NativeLayer.GetWindowLongPtr(window,-16);
        if (!NativeLayer.GetWindowRect(window, out var rect))
        { Dispose(); return new(false, "无法读取组件位置，保持普通悬浮。"); }
        NativeLayer.SetWindowLongPtr(window,-16,new nint((_oldStyle.ToInt64() & ~0x80000000L)|0x40000000L));
        if ((NativeLayer.GetWindowLongPtr(window, -16).ToInt64() & 0xC0000000L) != 0x40000000L)
        { Dispose(); return new(false, "无法设置桌面子窗口，已恢复普通悬浮。"); }
        NativeLayer.SetParent(window,host);
        if(NativeLayer.GetParent(window)!=host)
        {Dispose();return new(false,"Windows拒绝桌面附着，已恢复普通悬浮窗口。");}
        var point=new NativeLayer.Point {X=rect.Left,Y=rect.Top};
        if (!NativeLayer.ScreenToClient(host,ref point))
        { Dispose(); return new(false, "桌面坐标转换失败，已恢复普通悬浮。"); }
        if (!NativeLayer.SetWindowPos(window,0,point.X,point.Y,0,0,0x0001|0x0010|0x0020|0x0040))
        { Dispose(); return new(false,"桌面坐标转换失败，已恢复普通悬浮窗口。"); }
        if (!NativeLayer.IsWindow(host) || NativeLayer.GetParent(window) != host)
        { Dispose(); return new(false, "桌面宿主已失效，已恢复普通悬浮。"); }
        return new(true,"已固定到桌面");
    }
    public void Dispose()
    {
        if(_window!=0 && NativeLayer.IsWindow(_window))
        {
            var hasPosition = NativeLayer.GetWindowRect(_window,out var rect);
            NativeLayer.SetParent(_window,NativeLayer.IsWindow(_oldParent)?_oldParent:0);
            NativeLayer.SetWindowLongPtr(_window,-16,_oldStyle);
            var point=new NativeLayer.Point {X=rect.Left,Y=rect.Top};
            if(_oldParent!=0 && NativeLayer.IsWindow(_oldParent)) hasPosition &= NativeLayer.ScreenToClient(_oldParent,ref point);
            NativeLayer.SetWindowPos(_window,new nint(-2),point.X,point.Y,0,0,0x0001|0x0010|0x0020|(hasPosition ? 0u : 0x0002u));
        }
        _window=0;
    }
}

public static class FloatingWindowLayer
{
    public static void Apply(nint window,WindowLayer layer)=>WindowsHost.ApplyLayer(window,layer==WindowLayer.DesktopEmbedded?WindowLayer.Normal:layer);
}

internal static class NativeLayer
{
    internal delegate bool EnumWindowCallback(nint window,nint parameter);
    [StructLayout(LayoutKind.Sequential)] internal struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] internal struct Point {public int X,Y;}
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool EnumWindows(EnumWindowCallback callback,nint parameter);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern nint FindWindowEx(nint parent,nint after,string className,string? title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern int GetClassName(nint window,StringBuilder name,int maximum);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool IsWindow(nint window);
    [DllImport("user32.dll")]internal static extern nint GetParent(nint window);
    [DllImport("user32.dll",SetLastError=true)]internal static extern nint SetParent(nint window,nint parent);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]internal static extern nint GetWindowLongPtr(nint window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]internal static extern nint SetWindowLongPtr(nint window,int index,nint value);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool GetWindowRect(nint window,out Rect rect);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool ScreenToClient(nint window,ref Point point);
    [DllImport("user32.dll")]internal static extern nint GetWindowDpiAwarenessContext(nint window);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool AreDpiAwarenessContextsEqual(nint first,nint second);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);
}
