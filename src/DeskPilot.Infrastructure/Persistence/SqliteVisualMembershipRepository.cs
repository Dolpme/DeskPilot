using System.Globalization;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Files;
using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteVisualMembershipRepository(SqliteDatabase database) : IVisualMembershipRepository
{
    public async Task SaveAsync(VisualMembership membership, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await SaveWithinAsync(membership, connection, null, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task SaveWithinAsync(VisualMembership membership, SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO visual_memberships (path, zone_id, x, y, source, updated_at)
            VALUES ($path, $zone_id, $x, $y, $source, $updated_at)
            ON CONFLICT(path) DO UPDATE SET
                zone_id = excluded.zone_id,
                x = excluded.x,
                y = excluded.y,
                source = excluded.source,
                updated_at = excluded.updated_at;
            """;
        command.Parameters.AddWithValue("$path", membership.FilePath.Value);
        command.Parameters.AddWithValue("$zone_id", membership.ZoneId.ToString("D"));
        command.Parameters.AddWithValue("$x", membership.X);
        command.Parameters.AddWithValue("$y", membership.Y);
        command.Parameters.AddWithValue("$source", membership.Source.ToString());
        command.Parameters.AddWithValue("$updated_at", membership.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VisualMembership>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var memberships = new List<VisualMembership>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT path, zone_id, x, y, source, updated_at FROM visual_memberships ORDER BY path COLLATE NOCASE;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            memberships.Add(new VisualMembership(
                NormalizedPath.From(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetDouble(2),
                reader.GetDouble(3),
                Enum.Parse<AssignmentSource>(reader.GetString(4)),
                DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture)));
        }

        return memberships;
    }

    public async Task<bool> RemoveAsync(NormalizedPath path, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM visual_memberships WHERE path = $path;";
        command.Parameters.AddWithValue("$path", path.Value);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }
}
