using DeskPilot.Desktop;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class RuntimeOptionsTests
{
    [Fact]
    public void IsolatedRun_RequiresASeparateExplicitDataDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskPilotIsolated", Guid.NewGuid().ToString("N"));
        var options = RuntimeOptions.Parse(["--isolated", "--data-dir", directory, "--background"]);
        Assert.True(options.Isolated);
        Assert.True(options.Background);
        Assert.Equal(directory, options.DataDirectory);
        Assert.Throws<ArgumentException>(() => RuntimeOptions.Parse(["--isolated"]));
        var defaultDirectory = RuntimeOptions.Parse([]).DataDirectory;
        Assert.Throws<ArgumentException>(() => RuntimeOptions.Parse(["--isolated", "--data-dir", defaultDirectory]));
    }
}
