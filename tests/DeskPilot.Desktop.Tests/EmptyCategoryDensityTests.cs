using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DeskPilot.Desktop.Controls;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class EmptyCategoryDensityTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmptyCategory_PreservesHeaderAndExpansionIntentWithoutEmptyBody(bool expanded)
    {
        var empty = new FileGroupCard("文档", 0, new TextBlock { Text = "empty content" }, expanded);
        var populated = new FileGroupCard("文档", 1, new TextBlock { Text = "report.pdf" }, true);
        var window = new Window { Width = 380, Height = 400, Content = new StackPanel { Children = { empty, populated } } };
        window.Show();
        try
        {
            window.UpdateLayout();
            Assert.Equal(expanded, empty.Expander.IsExpanded);
            Assert.False(empty.FindControl<ContentControl>("GroupBody")!.IsVisible);
            Assert.True(populated.FindControl<ContentControl>("GroupBody")!.IsVisible);
            Assert.Contains(empty.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "GroupTitle" && t.Text == "文档" && t.IsEffectivelyVisible);
            Assert.Contains(empty.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "GroupCount" && t.Text == "0 项");
            Assert.True(empty.Bounds.Height < populated.Bounds.Height);
            Assert.NotNull(ToolTip.GetTip(empty));
        }
        finally { window.Close(); }
    }
}
