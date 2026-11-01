using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SqliteDesktopZoneRepositoryTests
{
    [Fact]
    public async Task SaveAndRead_PersistsZoneMetadata()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid():N}.db");
        try
        {
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var repository = new SqliteDesktopZoneRepository(database);
            var zone = DesktopZone.Create("Project files", 3, DateTimeOffset.UtcNow);

            await repository.SaveAsync(zone);
            var restored = await repository.GetByIdAsync(zone.Id)
                ?? throw new InvalidOperationException("Persisted zone was not found.");

            Assert.Equal(zone.Name, restored.Name);
            Assert.Equal(zone.SortOrder, restored.SortOrder);
            Assert.True(restored.IsVisible);
        }
        finally
        {
            foreach (var candidate in new[] { databasePath, databasePath + "-wal", databasePath + "-shm" })
            {
                if (File.Exists(candidate))
                    File.Delete(candidate);
            }
        }
    }
}
