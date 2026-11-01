using System.Text.Json;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Files;
using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteClassificationRuleRepository(SqliteDatabase database) : IClassificationRuleRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync(ClassificationRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await SaveWithinAsync(rule, connection, null, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task SaveWithinAsync(ClassificationRule rule, SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        var conditions = rule.Conditions.Select(condition => new ConditionDto(condition.Type, condition.Value)).ToArray();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO classification_rules (id, name, priority, is_enabled, target_zone_id, conditions_json)
            VALUES ($id, $name, $priority, $is_enabled, $target_zone_id, $conditions_json)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                priority = excluded.priority,
                is_enabled = excluded.is_enabled,
                target_zone_id = excluded.target_zone_id,
                conditions_json = excluded.conditions_json;
            """;
        command.Parameters.AddWithValue("$id", rule.Id.ToString("D"));
        command.Parameters.AddWithValue("$name", rule.Name);
        command.Parameters.AddWithValue("$priority", rule.Priority);
        command.Parameters.AddWithValue("$is_enabled", rule.IsEnabled ? 1 : 0);
        command.Parameters.AddWithValue("$target_zone_id", rule.TargetZoneId.ToString("D"));
        command.Parameters.AddWithValue("$conditions_json", JsonSerializer.Serialize(conditions, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ClassificationRule>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var rules = new List<ClassificationRule>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, priority, is_enabled, target_zone_id, conditions_json FROM classification_rules ORDER BY priority DESC, name COLLATE NOCASE;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var conditionDtos = JsonSerializer.Deserialize<ConditionDto[]>(reader.GetString(5), JsonOptions)
                ?? throw new InvalidOperationException("Stored classification conditions are invalid.");
            var conditions = conditionDtos
                .Select(item => ClassificationCondition.Create(item.Type, item.Value))
                .ToArray();
            rules.Add(ClassificationRule.Restore(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetInt32(3) == 1,
                Guid.Parse(reader.GetString(4)),
                conditions));
        }

        return rules;
    }

    private sealed record ConditionDto(ClassificationConditionType Type, string Value);
}
