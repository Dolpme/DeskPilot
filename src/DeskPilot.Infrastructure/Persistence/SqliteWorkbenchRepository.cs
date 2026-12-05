using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Files;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using DeskPilot.Application.Services;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteWorkbenchRepository(SqliteDatabase database) : IWorkbenchRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default)
    {
        var tasks = await new SqliteTaskRepository(database).GetAllAsync(cancellationToken).ConfigureAwait(false);
        var zones = await new SqliteDesktopZoneRepository(database).GetAllAsync(cancellationToken).ConfigureAwait(false);
        var memberships = await new SqliteVisualMembershipRepository(database).GetAllAsync(cancellationToken).ConfigureAwait(false);
        var rules = await new SqliteClassificationRuleRepository(database).GetAllAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value_json FROM app_settings WHERE key='workbench';";
        var json = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        var document = json is null ? new WorkbenchDocument() : JsonSerializer.Deserialize<WorkbenchDocument>(json, JsonOptions) ?? throw new InvalidDataException("Invalid workspace document.");
        var state = new WorkbenchState(tasks.ToArray(), zones.ToArray(), memberships.ToArray(), rules.ToArray(), document);
        if (json is not null && document.Version != 1)
            state.Validate();
        return state;
    }

    public async Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default)
    {
        state.Validate();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();
        await SaveWithinAsync(state, connection, transaction, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task MigrateGlobalFilesAsync(CancellationToken cancellationToken)
    {
        var prior = await LoadAsync(cancellationToken).ConfigureAwait(false);
        var next = prior.Document.Profiles.Length == 0 ? prior : GlobalFileMigration.Upgrade(prior, DateTimeOffset.UtcNow);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('classification_rules') WHERE name='is_builtin';";
        if (Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) == 0)
        {
            command.CommandText = "ALTER TABLE classification_rules ADD COLUMN is_builtin INTEGER NOT NULL DEFAULT 0;";
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        if (next.Document.Profiles.Length > 0)
        {
            next.Validate();
            await SaveWithinAsync(next, connection, transaction, cancellationToken).ConfigureAwait(false);
        }
        command.CommandText = "INSERT OR IGNORE INTO schema_migrations VALUES (3,strftime('%Y-%m-%dT%H:%M:%fZ','now')); PRAGMA user_version=3;";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SaveWithinAsync(WorkbenchState state, SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(state.Document, JsonOptions);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM visual_memberships; DELETE FROM classification_rules; DELETE FROM desktop_zones; DELETE FROM tasks;";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        foreach (var zone in state.Zones)
            await SqliteDesktopZoneRepository.SaveWithinAsync(zone, connection, transaction, cancellationToken).ConfigureAwait(false);
        foreach (var rule in state.Rules)
            await SqliteClassificationRuleRepository.SaveWithinAsync(rule, connection, transaction, cancellationToken).ConfigureAwait(false);
        foreach (var member in state.Memberships)
            await SqliteVisualMembershipRepository.SaveWithinAsync(member, connection, transaction, cancellationToken).ConfigureAwait(false);
        foreach (var task in state.Tasks)
            await SqliteTaskRepository.SaveWithinAsync(task, connection, transaction, cancellationToken).ConfigureAwait(false);
        command.CommandText = "INSERT INTO app_settings(key,value_json,updated_at) VALUES('workbench',$json,$now) ON CONFLICT(key) DO UPDATE SET value_json=excluded.value_json,updated_at=excluded.updated_at;";
        command.Parameters.AddWithValue("$json", payload);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task BackupAsync(string destination, CancellationToken cancellationToken = default)
    {
        var target = Path.GetFullPath(destination);
        using (new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
        }
        await using var source = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        await backup.OpenAsync(cancellationToken).ConfigureAwait(false);
        source.BackupDatabase(backup);
    }

    public async Task RestoreAsync(string source, CancellationToken cancellationToken = default)
    {
        var path = Path.GetFullPath(source);
        if (string.Equals(path, database.DatabasePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a backup, not the live database.");
        var candidateDb = new SqliteDatabase(path, readOnly: true);
        await using var candidate = await candidateDb.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (var check = candidate.CreateCommand())
        {
            check.CommandText = "PRAGMA quick_check;";
            if (!string.Equals(await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string, "ok", StringComparison.Ordinal))
                throw new InvalidDataException("Backup failed integrity check.");
            check.CommandText = "PRAGMA user_version;";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) > 3)
                throw new InvalidDataException("Backup requires a newer application.");
        }
        var state = await new SqliteWorkbenchRepository(candidateDb).LoadAsync(cancellationToken).ConfigureAwait(false);
        if (state.Document.Version != 1) state.Validate();
        var safeguard = database.DatabasePath + ".pre-restore-" + Guid.NewGuid().ToString("N") + ".db";
        // Build a standalone snapshot first. The live database may be unreadable.
        var staging = database.DatabasePath + ".restore-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var replacement = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = staging, Pooling = false }.ToString()))
            {
                await replacement.OpenAsync(cancellationToken).ConfigureAwait(false);
                candidate.BackupDatabase(replacement);
            }
            cancellationToken.ThrowIfCancellationRequested();
            await new SqliteDatabase(staging).InitializeAsync(cancellationToken).ConfigureAwait(false);
            (await new SqliteWorkbenchRepository(new(staging)).LoadAsync(cancellationToken).ConfigureAwait(false)).Validate();
            var preserved = new List<(string Original, string Saved)>();
            try
            {
                // No pooled connections exist; the application serializes restore with writes.
                foreach (var suffix in new[] { "-wal", "-shm" })
                    if (File.Exists(database.DatabasePath + suffix))
                    {
                        File.Move(database.DatabasePath + suffix, safeguard + suffix);
                        preserved.Add((database.DatabasePath + suffix, safeguard + suffix));
                    }
                if (File.Exists(database.DatabasePath))
                    File.Replace(staging, database.DatabasePath, safeguard);
                else
                    File.Move(staging, database.DatabasePath);
            }
            catch
            {
                foreach (var sidecar in preserved)
                    File.Move(sidecar.Saved, sidecar.Original);
                throw;
            }
        }
        finally
        {
            // Only this restore operation's GUID-named temporary copies are removed.
            // The selected source and the live database safeguard are retained.
            foreach (var temporary in Directory.EnumerateFiles(Path.GetDirectoryName(staging)!, Path.GetFileName(staging) + "*"))
                File.Delete(temporary);
        }
    }

    public async Task ExportConfigurationAsync(string destination, CancellationToken cancellationToken = default)
    {
        var state = await LoadAsync(cancellationToken).ConfigureAwait(false);
        var config = new Configuration(2, state.Document.ActiveProfileId, state.Document.Profiles, state.Zones,
            state.Rules.Select(r => new RuleConfiguration(r.Id, r.Name, r.Priority, r.TargetZoneId, r.Conditions.ToArray(), r.IsEnabled, r.IsBuiltIn)).ToArray(),
            state.Document.ZoneOptions, state.Document.Launchers, state.Document.DefaultRulesVersion, state.Document.AutoClassify);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(output, config, JsonOptions, cancellationToken).ConfigureAwait(false);
    }

    public async Task ImportConfigurationAsync(string source, CancellationToken cancellationToken = default)
    {
        if (new FileInfo(source).Length > 10 * 1024 * 1024)
            throw new InvalidDataException("Configuration exceeds 10 MiB.");
        await using var input = File.OpenRead(source);
        var config = await JsonSerializer.DeserializeAsync<Configuration>(input, JsonOptions, cancellationToken).ConfigureAwait(false) ?? throw new InvalidDataException("Invalid configuration.");
        if (config.Version is not (1 or 2))
            throw new InvalidDataException("Unsupported configuration version.");
        var state = await LoadAsync(cancellationToken).ConfigureAwait(false);
        var zones = config.Zones.Concat(state.Zones.Where(z => config.Zones.All(c => c.Id != z.Id))).ToArray();
        var rules = config.Rules.Select(r => ClassificationRule.Create(r.Name, r.Priority, r.TargetZoneId,
            r.Conditions.Select(c => ClassificationCondition.Create(c.Type, c.Value)), r.IsEnabled, r.Id, r.IsBuiltIn)).ToArray();
        var doc = state.Document with
        {
            ActiveProfileId = config.ActiveProfileId,
            Profiles = config.Profiles,
            ZoneOptions = config.ZoneOptions,
            Launchers = config.Launchers,
            Version = config.Version == 1 ? 1 : 2,
            DefaultRulesVersion = config.DefaultRulesVersion,
            AutoClassify = config.AutoClassify
        };
        var imported = state with
        {
            Zones = zones,
            Rules = rules,
            Memberships = state.Memberships.Where(m => m.Source == AssignmentSource.Manual).ToArray(),
            Document = doc
        };
        if (config.Version == 1) imported = GlobalFileMigration.Upgrade(imported, DateTimeOffset.UtcNow);
        await SaveAsync(imported, cancellationToken).ConfigureAwait(false);
    }

    private sealed record RuleConfiguration(Guid Id, string Name, int Priority, Guid TargetZoneId, ClassificationCondition[] Conditions, bool IsEnabled, bool IsBuiltIn = false);
    private sealed record Configuration(int Version, Guid ActiveProfileId, WorkspaceProfile[] Profiles, DesktopZone[] Zones, RuleConfiguration[] Rules, ZoneOptions[] ZoneOptions, Launcher[] Launchers, int DefaultRulesVersion = 0, bool AutoClassify = true);
}
