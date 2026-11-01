using Xunit;
using DeskPilot.Windows;

namespace DeskPilot.Windows.Tests;

public sealed class SystemIntegrationTests
{
    [Fact]
    public void DuplicateInstance_SignalsExistingInstanceWithoutAcquiringOwnership()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        using var first = new SingleInstanceGate(dir);
        using var second = new SingleInstanceGate(dir);
        Assert.True(first.IsPrimary);
        Assert.False(second.IsPrimary);
        Assert.True(first.HasActivationRequest());
        Assert.False(first.HasActivationRequest());
    }
    [Fact]
    public void Hotkey_ParsesModifiersAndRejectsBareKey()
    {
        var key = HotkeyBinding.Parse("Ctrl+Alt+Space");
        Assert.Equal(3u, key.Modifiers & 3u);
        Assert.Equal(32u, key.VirtualKey);
        Assert.Throws<ArgumentException>(() => HotkeyBinding.Parse("A"));
        Assert.Throws<ArgumentException>(() => HotkeyBinding.Parse("Ctrl+InvalidKey"));
    }
    [Fact]
    public void ShutdownRequest_DoesNotAlsoActivateWorkspace()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        using var primary = new SingleInstanceGate(dir);
        using var request = new SingleInstanceGate(dir, requestExit: true);
        Assert.True(primary.HasShutdownRequest());
        Assert.False(primary.HasShutdownRequest());
        Assert.False(primary.HasActivationRequest());
    }
}
