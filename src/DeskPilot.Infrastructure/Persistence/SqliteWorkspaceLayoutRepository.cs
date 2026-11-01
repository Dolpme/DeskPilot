using System.Text.Json;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteWorkspaceLayoutRepository(SqliteDatabase database) : IWorkspaceLayoutRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync(WorkspaceLayout layout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workspace_layouts (id, name, mode, updated_at, payload_json)
            VALUES ($id, $name, $mode, $updated_at, $payload_json)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                mode = excluded.mode,
                updated_at = excluded.updated_at,
                payload_json = excluded.payload_json;
            """;
        command.Parameters.AddWithValue("$id", layout.Id.ToString("D"));
        command.Parameters.AddWithValue("$name", layout.Name);
        command.Parameters.AddWithValue("$mode", layout.Mode.ToString());
        command.Parameters.AddWithValue("$updated_at", layout.UpdatedAt.ToString("O"));
        command.Parameters.AddWithValue("$payload_json", JsonSerializer.Serialize(layout, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkspaceLayout?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload_json FROM workspace_layouts WHERE id = $id LIMIT 1;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is string json ? JsonSerializer.Deserialize<WorkspaceLayout>(json, JsonOptions) : null;
    }

    public async Task<IReadOnlyList<WorkspaceLayout>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var layouts = new List<WorkspaceLayout>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload_json FROM workspace_layouts ORDER BY name COLLATE NOCASE;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var layout = JsonSerializer.Deserialize<WorkspaceLayout>(reader.GetString(0), JsonOptions);
            if (layout is not null)
            {
                layouts.Add(layout);
            }
        }

        return layouts;
    }
}
