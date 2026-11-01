using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SqliteWorkspaceLayoutRepositoryTests
{
    [Theory]
    [InlineData(WorkspaceMode.Unified)]
    [InlineData(WorkspaceMode.Floating)]
    public async Task SaveAndRead_PreservesLayoutModeAndWidgets(WorkspaceMode mode)
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid():N}.db");
        try
        {
            var database = new SqliteDatabase(databasePath);
            await database.InitializeAsync();
            var repository = new SqliteWorkspaceLayoutRepository(database);
            var widget = WidgetPlacement.Create(WidgetKind.Calendar, 20, 30, 400, 300, 2, "DISPLAY-1");
            var layout = WorkspaceLayout.Create("Test layout", mode, [widget], DateTimeOffset.UtcNow);

            await repository.SaveAsync(layout);
            var restored = await repository.GetByIdAsync(layout.Id)
                ?? throw new InvalidOperationException("Persisted layout was not found.");

            Assert.Equal(mode, restored.Mode);
            Assert.Equal(widget.Id, Assert.Single(restored.Widgets).Id);
            Assert.Equal("DISPLAY-1", restored.Widgets[0].DisplayId);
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
