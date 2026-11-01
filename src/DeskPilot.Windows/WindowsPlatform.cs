namespace DeskPilot.Windows;

/// <summary>
/// Minimal platform guard. Shell/window integration is intentionally deferred to P0 validation.
/// </summary>
public static class WindowsPlatform
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    public static void EnsureSupported()
    {
        if (!IsWindows)
        {
            throw new PlatformNotSupportedException("DeskPilot desktop integration requires Windows.");
        }
    }
}
