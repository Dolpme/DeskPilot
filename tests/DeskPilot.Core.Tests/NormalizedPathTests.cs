using DeskPilot.Core.Files;

namespace DeskPilot.Core.Tests;

public sealed class NormalizedPathTests
{
    [Fact]
    public void From_NormalizesDotSegments()
    {
        var root = Path.GetTempPath();
        var expected = NormalizedPath.From(Path.Combine(root, "DeskPilot", "file.txt"));
        var actual = NormalizedPath.From(Path.Combine(root, "DeskPilot", "nested", "..", "file.txt"));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void From_RejectsBlankPath()
    {
        Assert.Throws<ArgumentException>(() => NormalizedPath.From(" "));
    }

    [Fact]
    public void From_RejectsRelativePath()
    {
        Assert.Throws<ArgumentException>(() => NormalizedPath.From("relative\\file.txt"));
    }
}
