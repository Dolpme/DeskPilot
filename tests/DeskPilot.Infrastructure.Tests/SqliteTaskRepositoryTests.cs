using DeskPilot.Core.Tasks;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SqliteTaskRepositoryTests
{
    [Fact]
    public async Task SaveAndRead_RoundTripsTaskAndRecurrence()
    {
        var databasePath = CreateDatabasePath();
        try
        {
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var repository = new SqliteTaskRepository(database);
            var recurrence = RecurrenceRule.Create(RecurrenceFrequency.Weekly, 2, [DayOfWeek.Monday, DayOfWeek.Friday]);
            var task = TaskItem.Create(
                "Review CAD package", DateTimeOffset.UtcNow, "Check linked references", priority: TaskPriority.High,
                dueAt: DateTimeOffset.UtcNow.AddDays(2), recurrence: recurrence);

            await repository.SaveAsync(task);
            var restored = await repository.GetByIdAsync(task.Id)
                ?? throw new InvalidOperationException("Persisted task was not found.");
            var restoredRecurrence = restored.Recurrence
                ?? throw new InvalidOperationException("Persisted recurrence was not found.");

            Assert.Equal(task.Title, restored.Title);
            Assert.Equal(task.Priority, restored.Priority);
            Assert.Equal(RecurrenceFrequency.Weekly, restoredRecurrence.Frequency);
            Assert.Equal(2, restoredRecurrence.Interval);
            Assert.Equal(2, restoredRecurrence.DaysOfWeek.Count);
        }
        finally
        {
            DeleteDatabaseFiles(databasePath);
        }
    }

    [Fact]
    public async Task Delete_RemovesOnlyRequestedTask()
    {
        var databasePath = CreateDatabasePath();
        try
        {
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var repository = new SqliteTaskRepository(database);
            var first = TaskItem.Create("First", DateTimeOffset.UtcNow);
            var second = TaskItem.Create("Second", DateTimeOffset.UtcNow);
            await repository.SaveAsync(first);
            await repository.SaveAsync(second);

            Assert.True(await repository.DeleteAsync(first.Id));
            Assert.Null(await repository.GetByIdAsync(first.Id));
            Assert.NotNull(await repository.GetByIdAsync(second.Id));
        }
        finally
        {
            DeleteDatabaseFiles(databasePath);
        }
    }

    private static string CreateDatabasePath() => Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid():N}.db");

    private static void DeleteDatabaseFiles(string path)
    {
        foreach (var candidate in new[] { path, path + "-wal", path + "-shm" })
        {
            if (File.Exists(candidate))
            {
                File.Delete(candidate);
            }
        }
    }
}
