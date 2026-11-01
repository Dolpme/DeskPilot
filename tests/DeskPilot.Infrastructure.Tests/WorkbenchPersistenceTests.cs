using DeskPilot.Core.Tasks;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class WorkbenchPersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "workspace.db");
    private async Task<SqliteWorkbenchRepository> Repository()
    {
        var db = new SqliteDatabase(DbPath);
        await db.InitializeAsync();
        return new(db);
    }
    private static WorkbenchState Fixture()
    {
        var zone = DesktopZone.Create("文档", 0, DateTimeOffset.UtcNow);
        var profile = new WorkspaceProfile(Guid.NewGuid(), "工作", WorkspaceMode.Floating, "dark", 0.9,
            [new(Guid.NewGuid(), WidgetKind.Todo, -1000, 10, 320, 400, IsLocked: true)], [zone.Id]);
        var task = TaskItem.Create("持久化", DateTimeOffset.UtcNow, recurrence: RecurrenceRule.Create(RecurrenceFrequency.Daily));
        return new([task], [zone], [], [], new()
        {
            ActiveProfileId = profile.Id,
            Profiles = [profile],
            Notes = [new(Guid.NewGuid(), "便签", "自动保存内容", "sand", DateTimeOffset.UtcNow)],
            TaskDetails = [new(task.Id, ["重要"], [new(Guid.NewGuid(), "子任务")])]
        });
    }
    [Fact]
    public async Task Reopen_RoundTripsTasksNotesSubtasksAndGeometry()
    {
        var repo = await Repository();
        await repo.SaveAsync(Fixture());
        var restored = await (await Repository()).LoadAsync();
        Assert.Equal("持久化", Assert.Single(restored.Tasks).Title);
        Assert.Equal("自动保存内容", Assert.Single(restored.Document.Notes).Text);
        Assert.Equal("重要", Assert.Single(restored.Document.TaskDetails).Tags[0]);
        Assert.True(restored.ActiveProfile.Widgets[0].IsLocked);
        Assert.Equal(-1000, restored.ActiveProfile.Widgets[0].X);
        Assert.Single(await new SqliteTaskRepository(new SqliteDatabase(DbPath)).GetAllAsync());
    }
    [Fact]
    public async Task InvalidSnapshot_DoesNotOverwriteCommittedData()
    {
        var repo = await Repository();
        var state = Fixture();
        await repo.SaveAsync(state);
        await Assert.ThrowsAsync<ArgumentException>(() => repo.SaveAsync(state with { Document = state.Document with { ActiveProfileId = Guid.Empty } }));
        Assert.Equal("持久化", Assert.Single((await repo.LoadAsync()).Tasks).Title);
    }
    [Fact]
    public async Task BackupRestore_PreservesStateAndRejectsCorruption()
    {
        var repo = await Repository();
        var state = Fixture();
        await repo.SaveAsync(state);
        var backup = Path.Combine(_dir, "backup.db");
        await repo.BackupAsync(backup);
        await repo.SaveAsync(state with
        {
            Tasks = [],
            Document = state.Document with
            {
                TaskDetails = []
            }
        });
        await repo.RestoreAsync(backup);
        Assert.Single((await repo.LoadAsync()).Tasks);
        var corrupt = Path.Combine(_dir, "bad.db");
        await File.WriteAllTextAsync(corrupt, "corrupt");
        await Assert.ThrowsAnyAsync<Exception>(() => repo.RestoreAsync(corrupt));
        Assert.Single((await repo.LoadAsync()).Tasks);
        await Assert.ThrowsAsync<IOException>(() => repo.BackupAsync(backup));
    }
    [Fact]
    public async Task ConfigurationImport_DoesNotReplaceTaskOrNoteContent()
    {
        var repo = await Repository();
        var state = Fixture();
        await repo.SaveAsync(state);
        var config = Path.Combine(_dir, "config.json");
        await repo.ExportConfigurationAsync(config);
        await repo.SaveAsync(state with
        {
            Tasks = [state.Tasks[0].Rename("新任务内容")],
            Document = state.Document with
            {
                Notes = []
            }
        });
        await repo.ImportConfigurationAsync(config);
        var loaded = await repo.LoadAsync();
        Assert.Equal("新任务内容", loaded.Tasks[0].Title);
        Assert.Empty(loaded.Document.Notes);
    }
    [Fact]
    public async Task Restore_RepairsCorruptLiveDatabaseAndPreservesEvidence()
    {
        var repo = await Repository();
        await repo.SaveAsync(Fixture());
        var backup = Path.Combine(_dir, "good.db");
        await repo.BackupAsync(backup);
        await File.WriteAllTextAsync(DbPath, "damaged live database");
        await repo.RestoreAsync(backup);
        Assert.Equal("持久化", Assert.Single((await repo.LoadAsync()).Tasks).Title);
        var safeguard = Assert.Single(Directory.GetFiles(_dir, "*.pre-restore-*.db"));
        Assert.Equal("damaged live database", await File.ReadAllTextAsync(safeguard));
    }
    [Fact]
    public async Task FailedWrite_RollsBackAllTablesAndDocument()
    {
        var repo = await Repository();
        var state = Fixture();
        await repo.SaveAsync(state);
        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "CREATE TRIGGER fail_insert BEFORE INSERT ON tasks BEGIN SELECT RAISE(ABORT,'injected write failure'); END;";
            await cmd.ExecuteNonQueryAsync();
        }
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => repo.SaveAsync(state with { Tasks = [state.Tasks[0].Rename("未提交")] }));
        var actual = await repo.LoadAsync();
        Assert.Equal("持久化", Assert.Single(actual.Tasks).Title);
        Assert.Single(actual.Document.Notes);
        Assert.Single(actual.Zones);
    }
    [Fact]
    public async Task DuplicateTaskDetails_AreRejectedBeforeWriting()
    {
        var repo = await Repository();
        var state = Fixture();
        await repo.SaveAsync(state);
        var duplicate = state with
        {
            Document = state.Document with
            {
                TaskDetails = [state.Document.TaskDetails[0], state.Document.TaskDetails[0]]
            }
        };
        await Assert.ThrowsAsync<ArgumentException>(() => repo.SaveAsync(duplicate));
        Assert.Single((await repo.LoadAsync()).Document.TaskDetails);
    }
    [Fact]
    public async Task FutureSchema_IsRejectedWithoutResettingDatabase()
    {
        var repo = await Repository();
        await repo.SaveAsync(Fixture());
        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "PRAGMA user_version=999;";
            await cmd.ExecuteNonQueryAsync();
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => new SqliteDatabase(DbPath).InitializeAsync());
        Assert.Single((await repo.LoadAsync()).Tasks);
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
