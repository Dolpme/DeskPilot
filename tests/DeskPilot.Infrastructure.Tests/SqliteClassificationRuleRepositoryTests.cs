using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SqliteClassificationRuleRepositoryTests
{
    [Fact]
    public async Task SaveAndRead_PersistsRuleConditionsAndTargetZone()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid():N}.db");
        try
        {
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var zone = DesktopZone.Create("Documents", 0, DateTimeOffset.UtcNow);
            await new SqliteDesktopZoneRepository(database).SaveAsync(zone);
            var repository = new SqliteClassificationRuleRepository(database);
            var rule = ClassificationRule.Create(
                "PDF reports", 12, zone.Id,
                [
                    ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf"),
                    ClassificationCondition.Create(ClassificationConditionType.FileNameContains, "report")
                ]);

            await repository.SaveAsync(rule);
            var restored = Assert.Single(await repository.GetAllAsync());

            Assert.Equal(rule.Id, restored.Id);
            Assert.Equal(rule.TargetZoneId, restored.TargetZoneId);
            Assert.Equal(12, restored.Priority);
            Assert.Equal(2, restored.Conditions.Count);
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
