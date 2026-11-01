using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;
using System.Security.Cryptography;

namespace DeskPilot.Infrastructure.Tests;

public sealed class WorkbenchContentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotTests", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "data.db"));
        await db.InitializeAsync();
        var s = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await s.InitializeAsync();
        return s;
    }
    [Fact]
    public async Task NotesAndDock_PersistEditsDeletionAndReordering()
    {
        var s = await Open();
        var note = new StickyNote(Guid.NewGuid(), "便签", "内容", "sand", DateTimeOffset.UtcNow);
        await s.SaveNoteAsync(note);
        await s.SaveNoteAsync(note with
        {
            Text = "已修改"
        });
        var a = new Launcher(Guid.NewGuid(), "A", "https://example.com");
        var b = new Launcher(Guid.NewGuid(), "B", "https://example.org");
        await s.SaveLauncherAsync(a);
        await s.SaveLauncherAsync(b);
        await s.ReorderLauncherAsync(b.Id, 0);
        var reopened = await Open();
        Assert.Equal("已修改", Assert.Single(reopened.State.Document.Notes).Text);
        Assert.Equal(b.Id, reopened.State.Document.Launchers[0].Id);
        await reopened.DeleteNoteAsync(note.Id);
        Assert.Empty((await Open()).State.Document.Notes);
    }
    [Fact]
    public async Task DragClassificationAndRemove_OnlyChangeVisualMembership()
    {
        var s = await Open();
        var path = Path.Combine(_dir, "original.pdf");
        await File.WriteAllTextAsync(path, "Original contents remain here.");
        var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var first = await s.AddZoneAsync("A");
        var second = await s.AddZoneAsync("B");
        await s.AssignFilesAsync([path], first);
        await s.AssignFilesAsync([path], second);
        Assert.Equal(second, Assert.Single(s.State.Memberships).ZoneId);
        await s.SaveRuleAsync(ClassificationRule.Create("PDF", 1, first, [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]));
        await s.ApplyClassificationAsync([FileEntry.Create(path, FileSystemEntryKind.File)]);
        Assert.Equal(second, Assert.Single(s.State.Memberships).ZoneId);
        await s.RemoveMembershipAsync(path);
        await s.ApplyClassificationAsync([FileEntry.Create(path, FileSystemEntryKind.File)]);
        Assert.Equal(first, Assert.Single(s.State.Memberships).ZoneId);
        await s.RemoveMembershipAsync(path);
        Assert.Empty(s.State.Memberships);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }
    [Fact]
    public async Task UnsafeLauncher_IsRejectedWithoutPersisting()
    {
        var s = await Open();
        await Assert.ThrowsAsync<ArgumentException>(() => s.SaveLauncherAsync(new(Guid.NewGuid(), "unsafe", "javascript:alert(1)")));
        Assert.Empty((await Open()).State.Document.Launchers);
    }
    private sealed class DelayedCatalog : IFileCatalog
    {
        public TaskCompletionSource<CatalogResult> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default)
            => Interlocked.Increment(ref Calls) == 1 ? First.Task : Task.FromResult(new CatalogResult([FileEntry.Create(@"C:\new.txt", FileSystemEntryKind.File)], []));
        public FileEntry Inspect(string path) => FileEntry.Create(path, FileSystemEntryKind.File);
        public Task OpenAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevealAsync(string path, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    [Fact]
    public async Task Refresh_DoesNotPublishOldResultsAfterNewerRefresh()
    {
        var s = await Open();
        var catalog = new DelayedCatalog();
        var files = new FileWorkspaceService(s, catalog);
        var old = files.RefreshAsync();
        await files.RefreshAsync();
        catalog.First.SetResult(new([FileEntry.Create(@"C:\old.txt", FileSystemEntryKind.File)], []));
        await old;
        Assert.Equal("new.txt", Assert.Single(files.Files).Entry.Name);
    }
    [Fact]
    public async Task Refresh_DoesNotPublishPriorWorkspaceAfterSwitch()
    {
        var s = await Open();
        var catalog = new DelayedCatalog();
        var files = new FileWorkspaceService(s, catalog);
        var old = files.RefreshAsync();
        await s.SelectProfileAsync(s.State.Document.Profiles[1].Id);
        catalog.First.SetResult(new([FileEntry.Create(@"C:\old.txt", FileSystemEntryKind.File)], []));
        await old;
        Assert.Empty(files.Files);
    }
    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
