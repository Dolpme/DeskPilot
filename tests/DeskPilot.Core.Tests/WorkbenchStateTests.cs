using DeskPilot.Core.Workspaces;

namespace DeskPilot.Core.Tests;

public sealed class WorkbenchStateTests
{
    private static WorkbenchState Valid()
    {
        var p = new WorkspaceProfile(Guid.NewGuid(), "工作", WorkspaceMode.Floating, "dark", 0.9,
            [new(Guid.NewGuid(), WidgetKind.Todo, -1920, 20, 360, 500)], []);
        return WorkbenchState.Empty with
        {
            Document = new()
            {
                ActiveProfileId = p.Id,
                Profiles = [p]
            }
        };
    }
    [Fact] public void Valid_NegativeMonitorCoordinatesAreAllowed() => Valid().Validate();
    [Theory]
    [InlineData(double.NaN, 300, 0.9)]
    [InlineData(0, -1, 0.9)]
    [InlineData(0, 300, 1.1)]
    public void RejectsInvalidWindowGeometry(double x, double width, double opacity)
    {
        var state = Valid();
        var p = state.ActiveProfile;
        p = p with
        {
            Widgets = [p.Widgets[0] with { X = x, Width = width, Opacity = opacity }]
        };
        Assert.Throws<ArgumentException>(() => (state with { Document = state.Document with { Profiles = [p] } }).Validate());
    }
    [Fact]
    public void RejectsUnknownActiveProfile()
    {
        var state = Valid();
        Assert.Throws<ArgumentException>(() => (state with { Document = state.Document with { ActiveProfileId = Guid.NewGuid() } }).Validate());
    }
    [Theory]
    [InlineData("relative.txt", "identity")]
    [InlineData("C:\\fixture.txt", "")]
    public void RejectsInvalidStableIdentityReference(string path,string identity)
    {
        var state=Valid();
        Assert.Throws<ArgumentException>(()=>(state with {Document=state.Document with {FileIdentities=[new(path,identity)]}}).Validate());
    }
    [Fact]
    public void RejectsDuplicateStableIdentityPaths()
    {
        var state=Valid();
        Assert.Throws<ArgumentException>(()=>(state with {Document=state.Document with {FileIdentities=[new("C:\\fixture.txt","one"),new("c:\\FIXTURE.txt","two")]}}).Validate());
    }
}
