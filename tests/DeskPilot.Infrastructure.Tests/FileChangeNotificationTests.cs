using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Infrastructure.Tests;

public sealed class FileChangeNotificationTests
{
    [Fact]
    public void ReferenceOnlyChange_InvalidatesFilesWithoutInvalidatingOtherWidgets()
    {
        var original = WorkbenchState.Empty;
        var changed = original with { Document = original.Document with { ReferencedFiles = [Path.GetFullPath("reference.txt")] } };
        var between = typeof(WorkbenchService).Assembly.GetType("DeskPilot.Application.Services.WorkbenchChanges")!.GetMethod("Between")!;
        // Provide an unchanged active profile so this isolates the reference change.
        var profile = new WorkspaceProfile(Guid.NewGuid(), "工作", WorkspaceMode.Unified, "dark", 1, [], []);
        original = original with { Document = original.Document with { ActiveProfileId = profile.Id, Profiles = [profile] } };
        changed = changed with { Document = changed.Document with { ActiveProfileId = profile.Id, Profiles = original.Document.Profiles } };
        Assert.Equal(WorkbenchArea.Files, (WorkbenchArea)between.Invoke(null, [original, changed])!);
    }
}
