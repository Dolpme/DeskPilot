using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteDatabase
{
    private readonly string _connectionString;
    internal string DatabasePath
    {
        get;
    }

    public SqliteDatabase(string databasePath, bool readOnly = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var fullPath = Path.GetFullPath(databasePath);
        DatabasePath = fullPath;
        var directory = Path.GetDirectoryName(fullPath);
        if (!readOnly && !string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        int version;
        await using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA quick_check;";
            if (!string.Equals((string?)await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), "ok", StringComparison.Ordinal))
                throw new InvalidDataException("Database integrity check failed; restore a DeskPilot backup. No data was reset.");
            check.CommandText = "PRAGMA user_version;";
            version = Convert.ToInt32(await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
            if (version > 3)
                throw new InvalidDataException("Database was created by a newer DeskPilot version.");
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='tasks';";
            if (version < 3 && Convert.ToInt32(await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) > 0)
            {
                var path = fullMigrationBackupPath();
                await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
                await backup.OpenAsync(cancellationToken).ConfigureAwait(false);
                connection.BackupDatabase(backup);
            }
        }
        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS tasks (
                id TEXT PRIMARY KEY NOT NULL,
                title TEXT NOT NULL,
                notes TEXT NULL,
                list_id TEXT NULL,
                priority TEXT NOT NULL,
                due_at TEXT NULL,
                reminder_at TEXT NULL,
                created_at TEXT NOT NULL,
                is_completed INTEGER NOT NULL,
                completed_at TEXT NULL,
                recurrence_json TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_tasks_due_at ON tasks(due_at);
            CREATE INDEX IF NOT EXISTS ix_tasks_list_id ON tasks(list_id);
            CREATE TABLE IF NOT EXISTS desktop_zones (
                id TEXT PRIMARY KEY NOT NULL,
                name TEXT NOT NULL,
                sort_order INTEGER NOT NULL,
                is_visible INTEGER NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS classification_rules (
                id TEXT PRIMARY KEY NOT NULL,
                name TEXT NOT NULL,
                priority INTEGER NOT NULL,
                is_enabled INTEGER NOT NULL,
                target_zone_id TEXT NOT NULL,
                conditions_json TEXT NOT NULL,
                FOREIGN KEY(target_zone_id) REFERENCES desktop_zones(id) ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS ix_classification_rules_priority ON classification_rules(priority DESC);
            CREATE TABLE IF NOT EXISTS workspace_layouts (
                id TEXT PRIMARY KEY NOT NULL,
                name TEXT NOT NULL,
                mode TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                payload_json TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS visual_memberships (
                path TEXT PRIMARY KEY COLLATE NOCASE NOT NULL,
                zone_id TEXT NOT NULL,
                x REAL NOT NULL,
                y REAL NOT NULL,
                source TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                FOREIGN KEY(zone_id) REFERENCES desktop_zones(id) ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS ix_visual_memberships_zone ON visual_memberships(zone_id);
            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY NOT NULL,
                value_json TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY, applied_at TEXT NOT NULL);
            INSERT OR IGNORE INTO schema_migrations VALUES (2, strftime('%Y-%m-%dT%H:%M:%fZ','now'));
            """;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (version < 3)
            await new SqliteWorkbenchRepository(this).MigrateGlobalFilesAsync(cancellationToken).ConfigureAwait(false);
        string fullMigrationBackupPath() => DatabasePath + ".pre-r2-" + Guid.NewGuid().ToString("N") + ".db";
    }

    internal async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}
