using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Tests;

public sealed class GlobalMigrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotR2Migration", Guid.NewGuid().ToString("N"));
    private string PathName => Path.Combine(_dir, "legacy.db");
    private async Task<(Guid OldZone, Guid OtherZone)> Legacy()
    {
        var db = new SqliteDatabase(PathName);
        await db.InitializeAsync();
        var old = DesktopZone.Create("工作 · 文档", 0, DateTimeOffset.UtcNow);
        var other = DesktopZone.Create("日常 · 图像", 1, DateTimeOffset.UtcNow);
        var p = new WorkspaceProfile(Guid.NewGuid(), "工作", WorkspaceMode.Unified, "dark", 0.95, [new(Guid.NewGuid(), WidgetKind.FileBrowser, 0, 0, 380, 300, ZoneId: old.Id)], [old.Id]);
        var q = p with { Id = Guid.NewGuid(), Name = "日常", ZoneIds = [other.Id] };
        var state = new WorkbenchState([], [old, other], [VisualMembership.Create(Path.Combine(_dir, "keep.txt"), old.Id, 2, 0, AssignmentSource.Manual, DateTimeOffset.Parse("2026-10-01T00:00:00Z"))], [], new() { Version = 1, ActiveProfileId = p.Id, Profiles = [p, q], Notes = [new(Guid.NewGuid(), "旧便签", "必须保留", "sand", DateTimeOffset.UtcNow)] });
        await new SqliteWorkbenchRepository(db).SaveAsync(state);
        await Sql("PRAGMA user_version=2;");
        return (old.Id, other.Id);
    }
    private async Task Sql(string text)
    {
        await using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = PathName, Pooling = false }.ToString());
        await c.OpenAsync();
        await using var command = c.CreateCommand(); command.CommandText = text; await command.ExecuteNonQueryAsync();
    }
    [Fact]
    public async Task Migration_BacksUpV1PreservesManualAndNotesAndIsIdempotent()
    {
        await Legacy();
        await new SqliteDatabase(PathName).InitializeAsync();
        var state = await new SqliteWorkbenchRepository(new(PathName)).LoadAsync();
        Assert.Equal(2, state.Document.Version);
        Assert.Equal("必须保留", Assert.Single(state.Document.Notes).Text);
        Assert.Equal("文档", state.Zones.Single(z => z.Id == Assert.Single(state.Memberships).ZoneId).Name);
        Assert.Single(state.ActiveProfile.Widgets, w => w.Kind == WidgetKind.FileBrowser && w.ZoneId is null);
        var backup = Assert.Single(Directory.GetFiles(_dir, "*.pre-r2-*.db"));
        var old = await new SqliteWorkbenchRepository(new(backup, readOnly: true)).LoadAsync();
        Assert.Equal(1, old.Document.Version);
        Assert.Equal("工作 · 文档", old.Zones[0].Name);
        var rules = state.Rules.Select(r => r.Id).Order().ToArray();
        await new SqliteDatabase(PathName).InitializeAsync();
        Assert.Equal(rules, (await new SqliteWorkbenchRepository(new(PathName)).LoadAsync()).Rules.Select(r => r.Id).Order());
        Assert.Single(Directory.GetFiles(_dir, "*.pre-r2-*.db"));
    }
    [Fact]
    public async Task Migration_RecordsConflictingNormalizedManualPathsWithoutDiscardingEvidence()
    {
        var (_, other) = await Legacy();
        var alternate = Path.Combine(_dir, "keep.txt").Replace('\\', '/').Replace("'", "''");
        await Sql($"INSERT INTO visual_memberships VALUES ('{alternate}','{other:D}',0,0,'Manual','2026-11-01T00:00:00Z');");
        await new SqliteDatabase(PathName).InitializeAsync();
        var state = await new SqliteWorkbenchRepository(new(PathName)).LoadAsync();
        Assert.Equal("图像", state.Zones.Single(z => z.Id == Assert.Single(state.Memberships).ZoneId).Name);
        var conflict = Assert.Single(state.Document.FileMigration!.Conflicts);
        Assert.Equal(2, conflict.CandidateZoneIds.Length);
        Assert.Single(Directory.GetFiles(_dir, "*.pre-r2-*.db"));
    }
    [Fact]
    public async Task Migration_CommitFailureRollsBackDocumentAndSchemaVersion()
    {
        await Legacy();
        await Sql("CREATE TRIGGER reject_r2 BEFORE INSERT ON app_settings BEGIN SELECT RAISE(ABORT,'migration failure fixture'); END;");
        await Assert.ThrowsAsync<SqliteException>(() => new SqliteDatabase(PathName).InitializeAsync());
        var old = await new SqliteWorkbenchRepository(new(PathName)).LoadAsync();
        Assert.Equal(1, old.Document.Version);
        Assert.Contains(old.Zones, z => z.Name == "工作 · 文档");
        Assert.Single(old.Memberships);
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public async Task RestoreV1Backup_MigratesReplacementAndKeepsOriginalBackupUnmodified()
    {
        await Legacy();
        var repo = new SqliteWorkbenchRepository(new(PathName));
        var backup = Path.Combine(_dir,"original-backup.db");
        await repo.BackupAsync(backup);
        var before = await File.ReadAllBytesAsync(backup);
        await new SqliteDatabase(PathName).InitializeAsync();
        await repo.RestoreAsync(backup);
        var state = await repo.LoadAsync();
        Assert.Equal(2, state.Document.Version);
        Assert.Equal("必须保留", Assert.Single(state.Document.Notes).Text);
        Assert.Equal(before, await File.ReadAllBytesAsync(backup));
    }
    [Fact]
    public async Task RestoreMigrationFailure_KeepsLiveStateAndCleansOwnedStagingFiles()
    {
        await Legacy();
        await Sql("CREATE TRIGGER reject_r2 BEFORE INSERT ON app_settings BEGIN SELECT RAISE(ABORT,'restore migration failure fixture'); END;");
        var repo=new SqliteWorkbenchRepository(new(PathName));
        var bad=Path.Combine(_dir,"old-trigger-backup.db"); await repo.BackupAsync(bad);
        await Sql("DROP TRIGGER reject_r2;"); await new SqliteDatabase(PathName).InitializeAsync();
        var original=await repo.LoadAsync(); var backupBytes=await File.ReadAllBytesAsync(bad);
        await Assert.ThrowsAsync<SqliteException>(()=>repo.RestoreAsync(bad));
        Assert.Equal(original.Document.Notes,(await repo.LoadAsync()).Document.Notes);
        Assert.Equal(backupBytes,await File.ReadAllBytesAsync(bad));
        Assert.Empty(Directory.GetFiles(_dir,"*.restore-*"));
    }
}
