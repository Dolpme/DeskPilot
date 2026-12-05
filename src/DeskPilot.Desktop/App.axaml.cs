using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Threading;
using DeskPilot.Windows;

namespace DeskPilot.Desktop;

public sealed partial class App : Avalonia.Application
{
    private readonly string? _dataDirectory;
    private readonly bool _background;
    private readonly bool _isolated;
    private readonly SingleInstanceGate? _instance;
    private DesktopRuntime? _runtime;
    public App()
    {
    }
    internal App(string directory, bool background, SingleInstanceGate instance, bool isolated = false)
    {
        _dataDirectory = directory;
        _background = background;
        _instance = instance;
        _isolated = isolated;
    }
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime && _dataDirectory is not null)
        {
            lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _runtime = new DesktopRuntime(lifetime, _dataDirectory, _instance!, _isolated);
            Dispatcher.UIThread.Post(() => _ = _runtime.StartAsync(_background));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        RuntimeOptions options;
        try { options = RuntimeOptions.Parse(args); }
        catch (ArgumentException) { return 2; }
        Directory.CreateDirectory(options.DataDirectory);
        using var instance = new SingleInstanceGate(options.DataDirectory, options.ExitRequested);
        if (!instance.IsPrimary || options.ExitRequested)
            return 0;
        return AppBuilder.Configure(() => new App(options.DataDirectory, options.Background, instance, options.Isolated)).UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
