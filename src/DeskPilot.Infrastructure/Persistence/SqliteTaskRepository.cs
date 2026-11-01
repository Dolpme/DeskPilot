using System.Globalization;
using System.Text.Json;
using DeskPilot.Application.Abstractions;
using DeskPilot.Core.Tasks;
using Microsoft.Data.Sqlite;

namespace DeskPilot.Infrastructure.Persistence;

public sealed class SqliteTaskRepository(SqliteDatabase database) : ITaskRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await SaveWithinAsync(task, connection, null, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task SaveWithinAsync(TaskItem task, SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO tasks (id, title, notes, list_id, priority, due_at, reminder_at, created_at, is_completed, completed_at, recurrence_json)
            VALUES ($id, $title, $notes, $list_id, $priority, $due_at, $reminder_at, $created_at, $is_completed, $completed_at, $recurrence_json)
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                notes = excluded.notes,
                list_id = excluded.list_id,
                priority = excluded.priority,
                due_at = excluded.due_at,
                reminder_at = excluded.reminder_at,
                created_at = excluded.created_at,
                is_completed = excluded.is_completed,
                completed_at = excluded.completed_at,
                recurrence_json = excluded.recurrence_json;
            """;
        command.Parameters.AddWithValue("$id", task.Id.ToString("D"));
        command.Parameters.AddWithValue("$title", task.Title);
        command.Parameters.AddWithValue("$notes", DbValue(task.Notes));
        command.Parameters.AddWithValue("$list_id", DbValue(task.ListId?.ToString("D")));
        command.Parameters.AddWithValue("$priority", task.Priority.ToString());
        command.Parameters.AddWithValue("$due_at", DbValue(Format(task.DueAt)));
        command.Parameters.AddWithValue("$reminder_at", DbValue(Format(task.ReminderAt)));
        command.Parameters.AddWithValue("$created_at", task.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$is_completed", task.IsCompleted ? 1 : 0);
        command.Parameters.AddWithValue("$completed_at", DbValue(Format(task.CompletedAt)));
        command.Parameters.AddWithValue("$recurrence_json", DbValue(SerializeRecurrence(task.Recurrence)));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM tasks WHERE id = $id LIMIT 1;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadTask(reader) : null;
    }

    public async Task<IReadOnlyList<TaskItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tasks = new List<TaskItem>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM tasks ORDER BY created_at DESC;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            tasks.Add(ReadTask(reader));
        }

        return tasks;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM tasks WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    private static TaskItem ReadTask(SqliteDataReader reader)
    {
        var recurrenceJson = reader.IsDBNull(10) ? null : reader.GetString(10);
        return TaskItem.Restore(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)),
            Enum.Parse<TaskPriority>(reader.GetString(4)),
            ParseDate(reader, 5),
            ParseDate(reader, 6),
            DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture),
            reader.GetInt32(8) == 1,
            ParseDate(reader, 9),
            DeserializeRecurrence(recurrenceJson));
    }

    private static object DbValue(string? value) => (object?)value ?? DBNull.Value;

    private static string? Format(DateTimeOffset? value) =>
        value?.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseDate(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture);

    private static string? SerializeRecurrence(RecurrenceRule? rule)
    {
        if (rule is null)
        {
            return null;
        }

        var dto = new RecurrenceDto(rule.Frequency, rule.Interval, rule.DaysOfWeek.ToArray(), rule.DayOfMonth);
        return JsonSerializer.Serialize(dto, JsonOptions);
    }

    private static RecurrenceRule? DeserializeRecurrence(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var dto = JsonSerializer.Deserialize<RecurrenceDto>(json, JsonOptions)
            ?? throw new InvalidOperationException("Stored recurrence payload is invalid.");
        return RecurrenceRule.Create(dto.Frequency, dto.Interval, dto.DaysOfWeek, dto.DayOfMonth);
    }

    private sealed record RecurrenceDto(
        RecurrenceFrequency Frequency,
        int Interval,
        DayOfWeek[] DaysOfWeek,
        int? DayOfMonth);
}
