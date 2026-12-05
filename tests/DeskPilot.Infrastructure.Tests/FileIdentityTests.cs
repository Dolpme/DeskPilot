using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class FileIdentityTests : IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"DeskPilotIdentityTests",Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db=new SqliteDatabase(Path.Combine(_dir,"data.db")); await db.InitializeAsync();
        var service=new WorkbenchService(new SqliteWorkbenchRepository(db),new SystemClock()); await service.InitializeAsync(); return service;
    }
    [Fact]
    public async Task UniqueIdentityRename_TransfersOnlyVisualReferenceAndLabelsAcrossRestart()
    {
        using var service=await Open(); var old=NormalizedPath.From(Path.Combine(_dir,"before.pdf")); var next=NormalizedPath.From(Path.Combine(_dir,"after.pdf"));
        var zone=service.State.Zones.First().Id;
        await service.AssignFilesAsync([old.Value],zone); await service.SetFileLabelsAsync(old.Value,["important"]);
        await service.ReconcileFileIdentitiesAsync([new(old,FileSystemEntryKind.File,StableIdentity:"volume:123")],new HashSet<NormalizedPath>());
        await service.ReconcileFileIdentitiesAsync([new(next,FileSystemEntryKind.File,StableIdentity:"volume:123")],new HashSet<NormalizedPath>{old});
        using var reopened=await Open(); var membership=Assert.Single(reopened.State.Memberships);
        Assert.Equal(next,membership.FilePath); Assert.Equal(zone,membership.ZoneId); Assert.Equal(AssignmentSource.Manual,membership.Source);
        Assert.Equal(next.Value,Assert.Single(reopened.State.Document.FileLabels).Path);
        Assert.Equal(new[]{"important"},Assert.Single(reopened.State.Document.FileLabels).Tags);
        Assert.Equal(next.Value,Assert.Single(reopened.State.Document.FileIdentities).Path);
        Assert.Equal(next.Value, Assert.Single(reopened.State.Document.ReferencedFiles));
    }
    [Fact]
    public async Task AmbiguousIdentityOrExistingManualTarget_DoesNotGuessOrOverwrite()
    {
        using var service=await Open(); var old=NormalizedPath.From(Path.Combine(_dir,"before.pdf")); var one=NormalizedPath.From(Path.Combine(_dir,"one.pdf")); var two=NormalizedPath.From(Path.Combine(_dir,"two.pdf"));
        await service.AssignFilesAsync([old.Value],service.State.Zones.First().Id);
        await service.ReconcileFileIdentitiesAsync([new(old,FileSystemEntryKind.File,StableIdentity:"same")],new HashSet<NormalizedPath>());
        await service.ReconcileFileIdentitiesAsync([new(one,FileSystemEntryKind.File,StableIdentity:"same"),new(two,FileSystemEntryKind.File,StableIdentity:"same")],new HashSet<NormalizedPath>{old});
        Assert.Equal(old,Assert.Single(service.State.Memberships).FilePath);
        await service.AssignFilesAsync([one.Value],service.State.Zones.Last().Id);
        await service.ReconcileFileIdentitiesAsync([new(one,FileSystemEntryKind.File,StableIdentity:"same")],new HashSet<NormalizedPath>{old});
        Assert.Equal(2,service.State.Memberships.Length);
        Assert.Equal(service.State.Zones.Last().Id,service.State.Memberships.Single(m=>m.FilePath==one).ZoneId);
    }
    public void Dispose(){if(Directory.Exists(_dir))Directory.Delete(_dir,true);}
}
