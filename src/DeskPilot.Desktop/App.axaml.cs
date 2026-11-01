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
    private readonly SingleInstanceGate? _instance;
    private DesktopRuntime? _runtime;
    public App()
    {
    }
    internal App(string directory, bool background, SingleInstanceGate instance)
    {
        _dataDirectory = directory;
        _background = background;
        _instance = instance;
    }
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime && _dataDirectory is not null)
        {
            lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _runtime = new DesktopRuntime(lifetime, _dataDirectory, _instance!);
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
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPilot");
        for (var i = 0; i < args.Length; i++)
            if (args[i] == "--data-dir")
            {
                if (++i == args.Length)
                    return 2;
                directory = Path.GetFullPath(args[i]);
            }
        Directory.CreateDirectory(directory);
        using var instance = new SingleInstanceGate(directory, args.Contains("--exit"));
        if (!instance.IsPrimary || args.Contains("--exit"))
            return 0;
        return AppBuilder.Configure(() => new App(directory, args.Contains("--background"), instance)).UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
