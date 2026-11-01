using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SqliteVisualMembershipRepositoryTests
{
    [Fact]
    public async Task SaveAndRead_PersistsVisualReferenceWithoutTouchingTargetFile()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid():N}.db");
        var targetPath = Path.Combine(Path.GetTempPath(), $"deskpilot-user-file-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(targetPath, "do-not-change");
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var repository = new SqliteVisualMembershipRepository(database);
            var zone = DeskPilot.Core.Files.DesktopZone.Create("Test zone", 0, DateTimeOffset.UtcNow);
            await new SqliteDesktopZoneRepository(database).SaveAsync(zone);
            var membership = VisualMembership.Create(targetPath, zone.Id, 50, 60, AssignmentSource.Manual, DateTimeOffset.UtcNow);

            await repository.SaveAsync(membership);
            var restored = Assert.Single(await repository.GetAllAsync());

            Assert.Equal(NormalizedPath.From(targetPath), restored.FilePath);
            Assert.Equal(zone.Id, restored.ZoneId);
            Assert.True(File.Exists(targetPath));
            Assert.Equal("do-not-change", await File.ReadAllTextAsync(targetPath));
        }
        finally
        {
            foreach (var candidate in new[] { databasePath, databasePath + "-wal", databasePath + "-shm", targetPath })
            {
                if (File.Exists(candidate))
                    File.Delete(candidate);
            }
        }
    }
}
