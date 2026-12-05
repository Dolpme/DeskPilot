using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class SettingsTransactionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotSettingsTests", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_directory, "data.db"));
        await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        return service;
    }
    [Fact]
    public async Task SettingsAndRules_CommitTogetherAndPreserveManualMembershipAfterRestart()
    {
        using var service = await Open();
        var manual = Path.Combine(_directory, "manual.pdf");
        var computed = FileEntry.Create(Path.Combine(_directory, "computed.pdf"), FileSystemEntryKind.File);
        await service.AssignFilesAsync([manual], service.State.Zones.First().Id);
        await service.ApplyClassificationAsync([computed]);
        var rule = service.State.Rules.First();
        var draft = service.State.Rules.Select(r => r.Id != rule.Id ? r : ClassificationRule.Restore(r.Id, r.Name, r.Priority, false, r.TargetZoneId, r.Conditions, r.IsBuiltIn)).ToArray();
        var notifications = 0; service.Changed += (_, _) => notifications++;
        await service.SaveSettingsAsync(service.State.ActiveProfile with { Theme = "light" }, false, true, true, false, "Ctrl+Alt+Space", classificationRules: draft);
        Assert.Equal(1, notifications);
        Assert.Equal(manual, Assert.Single(service.State.Memberships).FilePath.Value);
        using var reopened = await Open();
        Assert.Equal("light", reopened.State.ActiveProfile.Theme);
        Assert.False(reopened.State.Rules.Single(r => r.Id == rule.Id).IsEnabled);
        Assert.Equal(AssignmentSource.Manual, Assert.Single(reopened.State.Memberships).Source);
    }
    [Fact]
    public async Task InvalidRuleDraft_DoesNotPartiallySaveAppearanceOrNotify()
    {
        using var service = await Open();
        var before = service.State;
        var invalid = ClassificationRule.Create("Missing category", 1, Guid.NewGuid(), [ClassificationCondition.Create(ClassificationConditionType.FileNameWildcard, "*")]);
        var notifications = 0; service.Changed += (_, _) => notifications++;
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveSettingsAsync(before.ActiveProfile with { Theme = "light" }, false, true, true, false, "Ctrl+Alt+Space", classificationRules: [invalid]));
        Assert.Same(before, service.State);
        Assert.Equal(0, notifications);
        using var reopened = await Open();
        Assert.Equal(before.ActiveProfile.Theme, reopened.State.ActiveProfile.Theme);
        Assert.Equal(before.Rules.Length, reopened.State.Rules.Length);
    }
    [Fact]
    public async Task RestoreDefaultDraft_RecreatesMissingCategoryAndKeepsCustomRule()
    {
        using var service = await Open();
        var removed = DefaultFileCategories.ZoneId("图像");
        await service.DeleteZoneAsync(removed);
        var customZone = await service.AddZoneAsync("项目资料");
        var custom = ClassificationRule.Create("客户规则", 5, customZone, [ClassificationCondition.Create(ClassificationConditionType.FileNameContains, "客户")]);
        await service.SaveRuleAsync(custom);
        var draft = DefaultFileCategories.Rules().Concat(service.State.Rules.Where(r => !r.IsBuiltIn)).ToArray();
        await service.SaveSettingsAsync(service.State.ActiveProfile, false, true, true, false, "Ctrl+Alt+Space", classificationRules: draft, restoreMissingDefaultCategories: true);
        Assert.Contains(service.State.Zones, z => z.Id == removed);
        Assert.Contains(service.State.Rules, r => r.Id == custom.Id);
        Assert.All(service.State.Document.Profiles, p => Assert.Contains(removed, p.ZoneIds));
        using var reopened = await Open();
        Assert.Contains(reopened.State.Zones, z => z.Id == removed);
        Assert.Contains(reopened.State.Rules, r => r.Id == custom.Id);
    }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
