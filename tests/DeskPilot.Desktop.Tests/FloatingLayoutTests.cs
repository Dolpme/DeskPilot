using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop.ViewModels;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FloatingLayoutTests
{
    private static WidgetState[] Defaults() => new[] { WidgetKind.Todo, WidgetKind.Calendar, WidgetKind.Notes, WidgetKind.AppDock, WidgetKind.FileBrowser }
        .Select(k => new WidgetState(Guid.NewGuid(), k, 0, 0, 500, 500)).ToArray();

    [Fact]
    public void UltrawideDefaultComponents_RemainCompact()
    {
        var result = FloatingLayoutViewModel.Arrange(Defaults(), new("ultrawide", 0, 0, 3440, 1272, 1, true));
        Assert.All(result.Where(w => w.Kind is not (WidgetKind.FileBrowser or WidgetKind.AppDock)), w => Assert.InRange(w.Width, 350, 380));
        var files = result.Single(w => w.Kind == WidgetKind.FileBrowser);
        Assert.InRange(files.Width, 430, 640);
        Assert.InRange(files.Height, 420, 560);
        var dock = result.Single(w => w.Kind == WidgetKind.AppDock);
        Assert.InRange(dock.Width, 350, 640);
        Assert.Equal(120, dock.Height);
        Assert.InRange(result.Single(w => w.Kind == WidgetKind.Calendar).Height, 440, 480);
        AssertNoOverlap(result, 1);
    }

    [Theory]
    [InlineData(1920, 1080, 1)]
    [InlineData(2560, 1528, 1.5)]
    public void DefaultComponents_UseEdgesAndLeaveTheCenterFreeWithoutOverlap(double width, double height, double scaling)
    {
        var widgets = Defaults();
        var display = new DisplayArea("screen", -width, -300, width, height, scaling, true);
        var result = FloatingLayoutViewModel.Arrange(widgets, display);
        Assert.Equal(widgets.Select(w => w.Id), result.Select(w => w.Id));
        AssertInsideDisplay(result, display);
        AssertNoOverlap(result, scaling);

        var calendar = result.Single(w => w.Kind == WidgetKind.Calendar);
        var notes = result.Single(w => w.Kind == WidgetKind.Notes);
        var files = result.Single(w => w.Kind == WidgetKind.FileBrowser);
        var todo = result.Single(w => w.Kind == WidgetKind.Todo);
        var dock = result.Single(w => w.Kind == WidgetKind.AppDock);
        Assert.Equal(calendar.X, notes.X);
        Assert.Equal(files.X + files.Width * scaling, todo.X + todo.Width * scaling, 6);
        Assert.True(files.X - (calendar.X + calendar.Width * scaling) >= width * 0.25);
        Assert.Equal(display.X + width / 2, dock.X + dock.Width * scaling / 2, 6);
        var centerX = display.X + width / 2;
        var centerY = display.Y + height * 0.4;
        Assert.DoesNotContain(result, w => centerX >= w.X && centerX < w.X + w.Width * scaling
            && centerY >= w.Y && centerY < w.Y + w.Height * scaling);
    }

    [Fact]
    public void Arrange_PreservesCustomInstancesAndNonGeometryState()
    {
        var defaults = Defaults();
        var zone = Guid.NewGuid();
        var note = Guid.NewGuid();
        var custom = new WidgetState(Guid.NewGuid(), WidgetKind.FileBrowser, 44, 55, 500, 600,
            IsLocked: true, IsCollapsed: true, Opacity: 0.7, Layer: WindowLayer.DesktopEmbedded, ZoneId: zone);
        var extra = new WidgetState(Guid.NewGuid(), WidgetKind.Notes, 66, 77, 380, 400,
            IsLocked: true, Layer: WindowLayer.Topmost, NoteId: note);
        var hidden = new WidgetState(Guid.NewGuid(), WidgetKind.Todo, 80, 90, 355, 310, IsVisible: false, DisplayId: "saved");
        var widgets = defaults.Concat(new[] { custom, extra, hidden }).ToArray();
        var display = new DisplayArea("screen", -1920, -200, 1920, 1080, 1, true);
        var result = FloatingLayoutViewModel.Arrange(widgets, display);
        Assert.Equal(widgets.Select(w => w.Id), result.Select(w => w.Id));
        foreach (var original in widgets)
        {
            var arranged = result.Single(w => w.Id == original.Id);
            Assert.Equal(original, arranged with { X = original.X, Y = original.Y, Width = original.Width, Height = original.Height, DisplayId = original.DisplayId });
        }
        Assert.Equal(hidden, result.Single(w => w.Id == hidden.Id));
        AssertInsideDisplay(result.Where(w => w.IsVisible).ToArray(), display);
        AssertNoOverlap(result.Where(w => defaults.Any(d => d.Id == w.Id)).ToArray(), display.Scaling);
    }

    [Fact]
    public void SmallDisplayFallback_KeepsHeadersReachableWithoutChangingVisibility()
    {
        var widgets = Defaults();
        var display = new DisplayArea("small", 200, -100, 1366, 728, 1, true);
        var result = FloatingLayoutViewModel.Arrange(widgets, display);
        AssertInsideDisplay(result, display);
        Assert.Equal(widgets.Select(w => w.IsVisible), result.Select(w => w.IsVisible));
        Assert.Equal(widgets.Select(w => w.IsCollapsed), result.Select(w => w.IsCollapsed));
        Assert.Equal(result.Length, result.Select(w => (w.X, w.Y)).Distinct().Count());
        Assert.All(result, w => Assert.InRange(w.Y + 44, display.Y, display.Y + display.Height));
    }

    private static void AssertInsideDisplay(WidgetState[] widgets, DisplayArea display)
    {
        foreach (var w in widgets)
        {
            Assert.Equal(display.Id, w.DisplayId);
            Assert.InRange(w.X, display.X, display.X + display.Width);
            Assert.InRange(w.Y, display.Y, display.Y + display.Height);
            Assert.True(w.X + w.Width * display.Scaling <= display.X + display.Width + 0.001);
            Assert.True(w.Y + w.Height * display.Scaling <= display.Y + display.Height + 0.001);
        }
    }

    private static void AssertNoOverlap(WidgetState[] widgets, double scaling)
    {
        foreach (var w in widgets)
        foreach (var other in widgets.Where(o => o.Id != w.Id))
            Assert.True(w.X + w.Width * scaling <= other.X || other.X + other.Width * scaling <= w.X
                || w.Y + w.Height * scaling <= other.Y || other.Y + other.Height * scaling <= w.Y,
                $"Overlapping {w.Kind} and {other.Kind}.");
    }
}
