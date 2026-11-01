using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
using DeskPilot.Core.Workspaces;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class WindowIntegrationTests
{
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch(Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if(failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [Fact]
    public void TaskbarCreatedMessage_RecreatesTrayAndRequestsLayoutRecovery() => OnSta(() =>
    {
        var displays = 0;
        var recovered = 0;
        using var host = new WindowsHost(() => { }, () => { }, () => { }, () => displays++);
        host.ExplorerRecovered += (_, _) => recovered++;
        SendMessage(host.Handle, RegisterWindowMessage("TaskbarCreated"), 0, 0);
        Assert.Equal(1, recovered);
        Assert.Equal(1, displays);
    });
    private sealed class PassiveForm : System.Windows.Forms.Form
    {
        protected override bool ShowWithoutActivation => true;
    }
    [Fact]
    public void LayerTransitions_DoNotActivateAndCanLeaveTopmost() => OnSta(() =>
    {
        using var form = new PassiveForm { ShowInTaskbar = false, Width = 240, Height = 100 };
        form.Show();
        var foreground = GetForegroundWindow();
        WindowsHost.ApplyLayer(form.Handle, WindowLayer.Topmost);
        Assert.NotEqual(0, GetWindowLong(form.Handle, -20) & 8);
        Assert.Equal(foreground, GetForegroundWindow());
        WindowsHost.ApplyLayer(form.Handle, WindowLayer.Desktop);
        Assert.Equal(0, GetWindowLong(form.Handle, -20) & 8);
        Assert.Equal(foreground, GetForegroundWindow());
        WindowsHost.ApplyLayer(form.Handle, WindowLayer.Normal);
        Assert.Equal(0, GetWindowLong(form.Handle, -20) & 8);
    });
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wparam, nint lparam);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
}
