using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class DesktopLayerTests
{
    [Fact]
    public void EmbeddedLayer_AttachesAsChildAndRestoresOriginalTopLevelGeometry()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                using var host=new System.Windows.Forms.Form { ShowInTaskbar=false, Left=30,Top=30,Width=600,Height=500 };
                using var child=new System.Windows.Forms.Form { ShowInTaskbar=false,Left=80,Top=90,Width=300,Height=240 };
                _ = host.Handle; _ = child.Handle;
                var original=child.Bounds;
                using(var layer=new DesktopEmbeddedLayer(host.Handle))
                {
                    Assert.True(layer.Attach(child.Handle).IsEmbedded);
                    Assert.Equal(host.Handle,GetParent(child.Handle));
                    Assert.NotEqual(0,GetWindowLong(child.Handle,-16)&0x40000000);
                }
                Assert.Equal(0,GetParent(child.Handle));
                Assert.Equal(0,GetWindowLong(child.Handle,-16)&0x40000000);
                Assert.Equal(original.Location,child.Bounds.Location);
            }
            catch(Exception e){failure=e;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if(failure is not null)ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [Fact]
    public void MissingDesktopHost_ReportsFallbackInsteadOfClaimingEmbedding()
    {
        using var layer=new DesktopEmbeddedLayer(0);
        var result=layer.Attach(0);
        Assert.False(result.IsEmbedded);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]private static extern int GetWindowLong(nint window,int index);
}
