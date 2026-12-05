using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class DesktopGeometryTests
{
    [Theory]
    [InlineData(240, 180)]
    [InlineData(-700, -300)]
    public void RepeatedDetachUpdateAttach_PreservesScreenCoordinates(int hostX, int hostY)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var host = new System.Windows.Forms.Form { Left = hostX, Top = hostY, Width = 900, Height = 700, ShowInTaskbar = false };
                using var child = new System.Windows.Forms.Form { Left = hostX + 70, Top = hostY + 80, Width = 350, Height = 300, ShowInTaskbar = false };
                _ = host.Handle; _ = child.Handle;
                using var layer = new DesktopEmbeddedLayer(host.Handle);
                for (var i = 0; i < 3; i++)
                {
                    var x = hostX + 70 + i * 20; var y = hostY + 80 + i * 20;
                    Assert.True(SetWindowPos(child.Handle, 0, x, y, 0, 0, 0x0001 | 0x0010 | 0x0004));
                    Assert.True(layer.Attach(child.Handle).IsEmbedded);
                    Assert.Equal(host.Handle, GetParent(child.Handle));
                    Assert.True(WindowsHost.TryGetScreenPosition(child.Handle, out var actualX, out var actualY));
                    Assert.Equal((x, y), (actualX, actualY));
                    Assert.True(layer.Attach(child.Handle).IsEmbedded);
                    layer.Dispose();
                    Assert.Equal(0, GetParent(child.Handle));
                    Assert.True(WindowsHost.TryGetScreenPosition(child.Handle, out actualX, out actualY));
                    Assert.Equal((x, y), (actualX, actualY));
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void InvalidWindowPosition_ReturnsFailureWithoutInventingCoordinates()
    {
        Assert.False(WindowsHost.TryGetScreenPosition(0, out var x, out var y));
        Assert.Equal((0, 0), (x, y));
    }

    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
