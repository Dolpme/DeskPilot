using DeskPilot.Core.Workspaces;

namespace DeskPilot.Core.Tests;

public sealed class WorkspaceLayoutTests
{
    [Theory]
    [InlineData(WorkspaceMode.Unified)]
    [InlineData(WorkspaceMode.Floating)]
    public void LayoutSupportsBothModes(WorkspaceMode mode)
    {
        var widget = WidgetPlacement.Create(WidgetKind.Todo, 10, 20, 320, 480);
        var layout = WorkspaceLayout.Create("Default", mode, [widget], DateTimeOffset.UtcNow);

        Assert.Equal(mode, layout.Mode);
        Assert.Single(layout.Widgets);
    }

    [Fact]
    public void WidgetRejectsNonPositiveDimensions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WidgetPlacement.Create(WidgetKind.Notes, 0, 0, 0, 200));
    }
}
