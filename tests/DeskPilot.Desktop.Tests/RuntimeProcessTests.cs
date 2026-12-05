using System.Diagnostics;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;
using Xunit.Abstractions;

namespace DeskPilot.Desktop.Tests;

public sealed class RuntimeProcessTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotRuntimeTests", Guid.NewGuid().ToString("N"));
    [Fact]
    public async Task BackgroundRuntime_RequestsDueReminderOnlyOnceAcrossRestartAndExitsCleanly()
    {
        static object? StartupValue()
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return key?.GetValue("DeskPilot");
        }
        var startupBefore = StartupValue();
        var db = new SqliteDatabase(Path.Combine(_dir, "deskpilot.db"));
        await db.InitializeAsync();
        using (var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()))
        {
            await service.InitializeAsync();
            await service.SaveTaskAsync(new("runtime reminder fixture", ReminderAt: DateTimeOffset.UtcNow.AddMinutes(-1)));
        }
        var log = Path.Combine(_dir, "runtime.log");
        async Task Run(bool expectReminder)
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "DeskPilot.exe")) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "--data-dir", _dir, "--background", "--isolated" } })!;
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while (DateTime.UtcNow < deadline && !process.HasExited)
                {
                    var text = File.Exists(log) ? await File.ReadAllTextAsync(log) : "";
                    if (expectReminder ? text.Contains("Reminder notification requested") : text.Split("Health:").Length >= 3)
                        break;
                    await Task.Delay(100);
                }
                Assert.False(process.HasExited);
                if (expectReminder)
                    Assert.Contains("Reminder notification requested", await File.ReadAllTextAsync(log));
                else
                    await Task.Delay(1500);
                using var shutdown = new SingleInstanceGate(_dir, requestExit: true);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await process.WaitForExitAsync(timeout.Token);
                Assert.Equal(0, process.ExitCode);
            }
            finally { if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); } }
        }
        await Run(true);
        await Run(false);
        var lines = await File.ReadAllLinesAsync(log);
        Assert.Single(lines, l => l.Contains("Reminder notification requested"));
        Assert.Equal(2, lines.Count(l => l.Contains("Clean shutdown")));
        Assert.Equal(2, lines.Count(l => l.Contains("Isolated run: global hotkey and startup registration skipped.")));
        Assert.Equal(startupBefore, StartupValue());
        output.WriteLine(string.Join(Environment.NewLine, lines));
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
    [Fact]
    public async Task RuntimeLog_RotatesOversizedLogAndBoundsHistory()
    {
        Directory.CreateDirectory(_dir);
        var log = Path.Combine(_dir, "runtime.log");
        await File.WriteAllTextAsync(log, new string('x', 1024 * 1024 + 1));
        await File.WriteAllTextAsync(log + ".1", "previous one");
        await File.WriteAllTextAsync(log + ".2", "previous two");
        await File.WriteAllTextAsync(log + ".3", "oldest");
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "DeskPilot.exe")) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "--data-dir", _dir, "--background", "--isolated" } })!;
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while(DateTime.UtcNow < deadline && !process.HasExited && !(await File.ReadAllTextAsync(log)).Contains("Startup complete")) await Task.Delay(100);
            Assert.False(process.HasExited);
            using var shutdown = new SingleInstanceGate(_dir, requestExit: true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(0, process.ExitCode);
            Assert.True(new FileInfo(log).Length < 1024 * 1024);
            Assert.True(new FileInfo(log + ".1").Length > 1024 * 1024);
            Assert.Equal("previous one", await File.ReadAllTextAsync(log + ".2"));
            Assert.Equal("previous two", await File.ReadAllTextAsync(log + ".3"));
            Assert.False(File.Exists(log + ".4"));
        }
        finally { if(!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); } }
    }
}
