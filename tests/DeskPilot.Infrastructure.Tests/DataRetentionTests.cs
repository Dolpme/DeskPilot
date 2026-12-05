using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Tasks;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class DataRetentionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotRetention", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var database = new SqliteDatabase(Path.Combine(_directory, "test.db"));
        await database.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        return service;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopeningRecurrence_PreservesSuccessorAndDoesNotGenerateDuplicates(bool editSuccessor)
    {
        using var service = await Open();
        var parent = await service.SaveTaskAsync(new("每日任务", DueAt: DateTimeOffset.UtcNow.AddDays(1), Recurrence: RecurrenceRule.Create(RecurrenceFrequency.Daily)));
        await service.SetCompletedAsync([parent]);
        var successor = Assert.Single(service.State.Tasks, t => t.Id != parent);
        if (editSuccessor)
            await service.SaveTaskAsync(new("已编辑下一次", "必须保留的新备注", DueAt: successor.DueAt, Recurrence: successor.Recurrence,
                Subtasks: [new(Guid.NewGuid(), "新子任务")]), successor.Id);

        await service.SetCompletedAsync([parent], false);
        using var reopened = await Open();
        Assert.False(reopened.State.Tasks.Single(t => t.Id == parent).IsCompleted);
        var retained = Assert.Single(reopened.State.Tasks, t => t.Id == successor.Id);
        if (editSuccessor)
        {
            Assert.Equal("必须保留的新备注", retained.Notes);
            Assert.Equal("新子任务", Assert.Single(reopened.State.Document.TaskDetails.Single(d => d.TaskId == successor.Id).Subtasks).Title);
        }
        await reopened.SetCompletedAsync([parent]);
        Assert.Equal(2, reopened.State.Tasks.Length);
        Assert.Equal(successor.Id, reopened.State.Document.TaskDetails.Single(d => d.TaskId == parent).NextTaskId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingZone_PreservesExternalReferencesAcrossRefreshAndRestart(bool automatic)
    {
        using var service = await Open();
        await service.SetAutoClassificationAsync(automatic);
        var path = Path.Combine(_directory, "external.txt");
        await File.WriteAllTextAsync(path, "original fixture content");
        var zone = await service.AddZoneAsync("测试分区");
        await service.AssignFilesAsync([path], zone);
        await service.SetFileLabelsAsync(path, ["重要"]);
        var files = new FileWorkspaceService(service, new ExternalCatalog());
        await files.RefreshAsync();
        Assert.Single(files.Files);
        await service.DeleteZoneAsync(zone);

        using var reopened = await Open();
        files = new(reopened, new ExternalCatalog());
        await files.RefreshAsync();
        var retained = Assert.Single(files.Files);
        Assert.Equal(NormalizedPath.From(path), retained.Entry.Path);
        Assert.Equal(new[] { "重要" }, retained.Tags);
        Assert.DoesNotContain(reopened.State.Memberships, m => m.ZoneId == zone);
        if (!automatic) Assert.Null(retained.ZoneId);
        Assert.Equal("original fixture content", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task DeletingZone_ReassignmentIsManualAndRejectsInvalidTargetsWithoutLosingReferences()
    {
        using var service = await Open();
        var source = await service.AddZoneAsync("原分区");
        var target = await service.AddZoneAsync("目标分区");
        var path = Path.Combine(_directory, "external.pdf");
        await service.AssignFilesAsync([path], source);
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteZoneAsync(source, source));
        Assert.Equal(source, Assert.Single(service.State.Memberships).ZoneId);
        await service.DeleteZoneAsync(source, target);
        await service.ApplyClassificationAsync([FileEntry.Create(path, FileSystemEntryKind.File)]);
        using var reopened = await Open();
        var retained = Assert.Single(reopened.State.Memberships);
        Assert.Equal(target, retained.ZoneId);
        Assert.Equal(AssignmentSource.Manual, retained.Source);
    }

    private sealed class ExternalCatalog : IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default) => Task.FromResult(new CatalogResult([], []));
        public FileEntry Inspect(string path) => FileEntry.Create(path, FileSystemEntryKind.File);
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
