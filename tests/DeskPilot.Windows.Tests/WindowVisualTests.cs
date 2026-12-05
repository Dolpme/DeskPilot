using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class WindowVisualTests
{
    [Fact]
    public void NativeRoundedRegion_ExcludesCornersAndResetsWhenMaximized()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                using var form=new System.Windows.Forms.Form { Width=600,Height=400,FormBorderStyle=System.Windows.Forms.FormBorderStyle.None };
                var handle=form.Handle;
                Assert.True(WindowVisuals.RoundWindow(handle,22));
                var region=CreateRectRgn(0,0,0,0);
                try
                {
                    Assert.NotEqual(0,GetWindowRgn(handle,region));
                    Assert.False(PtInRegion(region,0,0));
                    Assert.True(PtInRegion(region,300,200));
                    Assert.True(WindowVisuals.RoundWindow(handle,22,square:true));
                    Assert.Equal(0,GetWindowRgn(handle,region));
                }
                finally { DeleteObject(region); }
            }
            catch(Exception e){failure=e;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if(failure is not null)ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [DllImport("gdi32.dll")]private static extern nint CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("user32.dll")]private static extern int GetWindowRgn(nint window,nint region);
    [DllImport("gdi32.dll")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool PtInRegion(nint region,int x,int y);
    [DllImport("gdi32.dll")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool DeleteObject(nint value);
}
