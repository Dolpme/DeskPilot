using System.Runtime.InteropServices;
using Microsoft.Win32;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Windows;

/// <summary>Owns the native message sink, tray and global hotkey. No business data lives here.</summary>
public sealed class WindowsHost : NativeWindow, IDisposable
{
    private readonly NotifyIcon _tray;
    private readonly uint _taskbarCreated;
    private readonly Action _show;
    private readonly Action _displayChanged;
    private readonly WinEventCallback _windowEvent;
    private readonly nint _eventHook;
    private readonly Dictionary<nint,DesktopEmbeddedLayer> _embedded = [];
    public WindowLayerResult ApplyWindowLayer(nint window, WindowLayer layer)
    {
        if(layer != WindowLayer.DesktopEmbedded)
        {
            ReleaseWindow(window);
            FloatingWindowLayer.Apply(window,layer);
            return new(false, layer==WindowLayer.Desktop ? "普通悬浮 · 置底（非桌面嵌入）" : "普通悬浮");
        }
        if (_embedded.TryGetValue(window, out var stale) && !stale.IsHostAvailable) ReleaseWindow(window);
        if(!_embedded.TryGetValue(window,out var embedded)) _embedded[window]=embedded=new(DesktopEmbeddedLayer.FindDesktopHost());
        var result=embedded.Attach(window);
        if(!result.IsEmbedded) { ReleaseWindow(window); FloatingWindowLayer.Apply(window,WindowLayer.Normal); }
        return result;
    }
    public static bool TryGetScreenPosition(nint window, out int x, out int y)
    {
        x = y = 0;
        if (!NativeLayer.IsWindow(window) || !NativeLayer.GetWindowRect(window, out var rect)) return false;
        x = rect.Left; y = rect.Top;
        return true;
    }
    public void ReleaseWindow(nint window) { if(_embedded.Remove(window,out var layer))layer.Dispose(); }
    public event EventHandler? ExplorerRecovered;
    public event EventHandler? LayerInvalidated;
    public string? HotkeyError
    {
        get; private set;
    }
    public WindowsHost(Action show, Action switchMode, Action exit, Action displayChanged, Action? manageDesktop = null)
    {
        _show = show;
        _displayChanged = displayChanged;
        CreateHandle(new CreateParams { Caption = "DeskPilot message sink", Style = 0 });
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        var menu = new ContextMenuStrip();
        menu.Items.Add("显示工作台 / 桌面组件", null, (_, _) => show());
        menu.Items.Add("管理自由桌面", null, (_, _) => (manageDesktop ?? show)());
        menu.Items.Add("切换整合 / 自由桌面", null, (_, _) => switchMode());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 DeskPilot", null, (_, _) => exit());
        _tray = new NotifyIcon { Text = "DeskPilot · 本地桌面工作台", Icon = CreateIcon(), ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => show();
        _tray.BalloonTipClicked += (_, _) => show();
        _windowEvent = (_, eventId, _, _, _, _, _) =>
        {
            if (eventId is 3 or 0x0017 or 0x0020) // foreground, minimize-end, desktop switch
                LayerInvalidated?.Invoke(this, EventArgs.Empty);
        };
        _eventHook = SetWinEventHook(3, 0x0020, 0, _windowEvent, 0, 0, 0);
    }
    public bool RegisterHotkey(string value)
    {
        UnregisterHotKey(Handle, 1);
        try
        {
            var binding = HotkeyBinding.Parse(value);
            if (!RegisterHotKey(Handle, 1, binding.Modifiers, binding.VirtualKey))
            {
                HotkeyError = "快捷键已被其他程序占用，请更换组合。";
                return false;
            }
            HotkeyError = null;
            return true;
        }
        catch (ArgumentException ex) { HotkeyError = ex.Message; return false; }
    }
    public void NotifyReminder(int count) => _tray.ShowBalloonTip(8000, "DeskPilot 待办提醒", $"有 {count} 项待办需要处理。打开工作台查看或稍后提醒。", ToolTipIcon.Info);
    public static void SetStartup(bool enabled, string executable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled)
            key.SetValue("DeskPilot", "\"" + Path.GetFullPath(executable) + "\" --background");
        else
            key.DeleteValue("DeskPilot", false);
    }
    public static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return key?.GetValue("DeskPilot") is string;
    }
    public static void ApplyLayer(nint window, WindowLayer layer)
    {
        // Public z-order API; desktop mode stays above wallpaper without unsupported Explorer parenting.
        var after = layer switch
        {
            WindowLayer.Topmost => new nint(-1),
            WindowLayer.Desktop => new nint(1),
            _ => new nint(-2)
        };
        SetWindowPos(window, after, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
            _show();
        else if ((uint)m.Msg == _taskbarCreated)
        {
            _tray.Visible = false;
            _tray.Visible = true;
            ExplorerRecovered?.Invoke(this, EventArgs.Empty);
            _displayChanged();
        }
        else if (m.Msg is 0x007E or 0x02E0)
            _displayChanged();
        base.WndProc(ref m);
    }
    private static Icon CreateIcon()
    {
        using var stream = typeof(WindowsHost).Assembly.GetManifestResourceStream("DeskPilot.Product.ico")
            ?? throw new InvalidOperationException("DeskPilot product icon resource is missing.");
        using var icon = new Icon(stream, 32, 32);
        return (Icon)icon.Clone();
    }
    public void Dispose()
    {
        foreach(var layer in _embedded.Values)layer.Dispose();
        _embedded.Clear();
        if (_eventHook != 0)
            UnhookWinEvent(_eventHook);
        UnregisterHotKey(Handle, 1);
        _tray.Visible = false;
        _tray.Icon?.Dispose();
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        DestroyHandle();
    }
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnregisterHotKey(nint hWnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    private delegate void WinEventCallback(nint hook, uint eventId, nint window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint minimum, uint maximum, nint module, WinEventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnhookWinEvent(nint hook);
}
