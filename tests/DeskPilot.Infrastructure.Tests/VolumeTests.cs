using System.Diagnostics;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;
using Xunit.Abstractions;

namespace DeskPilot.Infrastructure.Tests;

public sealed class VolumeTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotVolumeTests", Guid.NewGuid().ToString("N"));
    [Fact]
    public async Task TenThousandReferences_RoundTripAndClassifyWithoutTouchingTargets()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "volume.db"));
        await db.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        var zone = service.State.ActiveProfile.ZoneIds[0];
        // Synthetic non-existing paths deliberately verify that references do not own files.
        var paths = Enumerable.Range(0, 10000).Select(i => Path.Combine(_dir, "referenced", $"file-{i:D5}.pdf")).ToArray();
        var watch = Stopwatch.StartNew();
        await service.AssignFilesAsync(paths, zone);
        var write = watch.ElapsedMilliseconds;
        watch.Restart();
        var state = await new SqliteWorkbenchRepository(db).LoadAsync();
        var read = watch.ElapsedMilliseconds;
        Assert.Equal(10000, state.Memberships.Length);
        var rule = ClassificationRule.Create("PDF", 1, zone, [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]);
        await service.SaveRuleAsync(rule);
        watch.Restart();
        var preview = service.PreviewClassification(paths.Select(p => FileEntry.Create(p, FileSystemEntryKind.File)));
        var classify = watch.ElapsedMilliseconds;
        Assert.Equal(10000, preview.Count);
        Assert.False(Directory.Exists(Path.Combine(_dir, "referenced")));
        output.WriteLine($"10000 references: write={write}ms, read={read}ms, classification={classify}ms. Synthetic metadata fixture; no target files created.");
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
