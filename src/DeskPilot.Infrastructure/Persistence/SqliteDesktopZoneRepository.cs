using System.Globalization;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Files;
using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteDesktopZoneRepository(SqliteDatabase database) : IDesktopZoneRepository
{
    public async Task SaveAsync(DesktopZone zone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(zone);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await SaveWithinAsync(zone, connection, null, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task SaveWithinAsync(DesktopZone zone, SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO desktop_zones (id, name, sort_order, is_visible, created_at)
            VALUES ($id, $name, $sort_order, $is_visible, $created_at)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                sort_order = excluded.sort_order,
                is_visible = excluded.is_visible;
            """;
        command.Parameters.AddWithValue("$id", zone.Id.ToString("D"));
        command.Parameters.AddWithValue("$name", zone.Name);
        command.Parameters.AddWithValue("$sort_order", zone.SortOrder);
        command.Parameters.AddWithValue("$is_visible", zone.IsVisible ? 1 : 0);
        command.Parameters.AddWithValue("$created_at", zone.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DesktopZone?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, sort_order, is_visible, created_at FROM desktop_zones WHERE id = $id LIMIT 1;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadZone(reader)
            : null;
    }

    public async Task<IReadOnlyList<DesktopZone>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var zones = new List<DesktopZone>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, sort_order, is_visible, created_at FROM desktop_zones ORDER BY sort_order, name COLLATE NOCASE;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            zones.Add(ReadZone(reader));
        }

        return zones;
    }

    private static DesktopZone ReadZone(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        reader.GetString(1),
        reader.GetInt32(2),
        reader.GetInt32(3) == 1,
        DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture));
}
