using DeskPilot.Core.Workspaces;

namespace DeskPilot.Core.Tests;

public sealed class DisplayLayoutTests
{
    [Fact]
    public void RemovedMonitor_RecoversToPrimaryVisibleWorkArea()
    {
        var w = new WidgetState(Guid.NewGuid(), WidgetKind.Notes, -1800, 100, 400, 500, DisplayId: "removed");
        var result = DisplayLayout.Recover(w, [new("primary", 0, 0, 1920, 1040, 1.5, true)]);
        Assert.Equal("primary", result.DisplayId);
        Assert.True(result.X >= 0 && result.Y >= 0);
        Assert.True(result.X + result.Width * 1.5 <= 1920);
    }
    [Fact]
    public void MixedDpi_UsesPhysicalPositionAndDipSize()
    {
        var w = new WidgetState(Guid.NewGuid(), WidgetKind.Calendar, -1600, 0, 1000, 1000, DisplayId: "left");
        var result = DisplayLayout.Recover(w, [new("primary", 0, 0, 1920, 1040, 1, true), new("left", -1600, 0, 1600, 900, 2)]);
        Assert.Equal(-1600, result.X);
        Assert.Equal(800, result.Width);
        Assert.Equal(450, result.Height);
        Assert.Equal("left", result.DisplayId);
    }
}
