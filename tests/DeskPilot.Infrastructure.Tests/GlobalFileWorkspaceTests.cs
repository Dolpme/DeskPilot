using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;
using DeskPilot.Infrastructure.Persistence;

namespace DeskPilot.Infrastructure.Tests;

public sealed class GlobalFileWorkspaceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DeskPilotR2Tests", Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "data.db"));
        await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock());
        await service.InitializeAsync();
        return service;
    }
    [Fact]
    public async Task FirstRun_ClassifiesRealMetadataIntoTenGlobalCategoriesWithoutFictionalContent()
    {
        using var service = await Open();
        Assert.Equal(new[] { "文档", "图像", "压缩包", "安装程序", "视频音频", "工程设计", "代码资料", "快捷方式", "未分类", "文件夹" }, service.State.Zones.OrderBy(z => z.SortOrder).Select(z => z.Name));
        Assert.Empty(service.State.Tasks);
        Assert.Empty(service.State.Document.Notes);
        var entries = new[] { ("report.pdf", "文档"), ("photo.PNG", "图像"), ("backup.7z", "压缩包"), ("setup.msi", "安装程序"), ("clip.mp4", "视频音频"), ("drawing.dwg", "工程设计"), ("main.cs", "代码资料"), ("app.lnk", "快捷方式"), ("unknown.xyzabc", "未分类") };
        foreach (var (name, category) in entries)
        {
            var entry = new FileEntry(NormalizedPath.From(Path.Combine(_dir, name)), FileSystemEntryKind.File);
            var result = Assert.Single(service.PreviewClassification([entry]));
            Assert.Equal(category, service.State.Zones.Single(z => z.Id == result.TargetZoneId).Name);
        }
        var folder = new FileEntry(NormalizedPath.From(Path.Combine(_dir, "folder.pdf")), FileSystemEntryKind.Directory);
        Assert.Equal("文件夹", service.State.Zones.Single(z => z.Id == Assert.Single(service.PreviewClassification([folder])).TargetZoneId).Name);
    }
    [Fact]
    public async Task ProfileSwitch_DoesNotChangeGlobalMembershipOrRuleEvaluation()
    {
        using var service = await Open();
        var zone = service.State.Zones.First();
        var path = Path.Combine(_dir, "reference.txt");
        await File.WriteAllTextAsync(path, "original");
        await service.AssignFilesAsync([path], zone.Id);
        var entry = new FileEntry(NormalizedPath.From(path), FileSystemEntryKind.File);
        foreach (var profile in service.State.Document.Profiles)
        {
            await service.SelectProfileAsync(profile.Id);
            var preview = Assert.Single(service.PreviewClassification([entry]));
            Assert.Equal(ClassificationDisposition.ManualAssignmentPreserved, preview.Disposition);
            Assert.Equal(zone.Id, preview.TargetZoneId);
            await service.ApplyClassificationAsync([entry]);
            Assert.Equal(zone.Id, Assert.Single(service.State.Memberships).ZoneId);
        }
        Assert.Equal("original", await File.ReadAllTextAsync(path));
    }
    [Fact]
    public async Task DefaultFloatingLayout_UsesOneAggregateFileWindowInEveryProfile()
    {
        using var service = await Open();
        foreach (var profile in service.State.Document.Profiles)
        {
            var file = Assert.Single(profile.Widgets, w => w.Kind == WidgetKind.FileBrowser);
            Assert.Null(file.ZoneId);
            Assert.True(file.IsVisible);
        }
    }
    [Fact]
    public async Task UserRuleWithLowNumericPriority_PrecedesDefaults_AndManualAssignmentWins()
    {
        using var service = await Open();
        var custom = await service.AddZoneAsync("客户资料");
        await service.SaveRuleAsync(ClassificationRule.Create("客户PDF", int.MinValue, custom, [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, ".pdf")]));
        var entry = new FileEntry(NormalizedPath.From(Path.Combine(_dir, "customer.pdf")), FileSystemEntryKind.File);
        Assert.Equal(custom, Assert.Single(service.PreviewClassification([entry])).TargetZoneId);
        var manual = service.State.Zones.Single(z => z.Name == "图像").Id;
        await service.AssignFilesAsync([entry.Path.Value], manual);
        await service.ApplyClassificationAsync([entry]);
        Assert.Equal(manual, Assert.Single(service.State.Memberships).ZoneId);
        using var reopened = await Open();
        Assert.Contains(reopened.State.Rules, r => r.Name == "客户PDF");
        Assert.Equal(manual, Assert.Single(reopened.State.Memberships).ZoneId);
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public async Task ConfigurationRoundTrip_PreservesDefaultRuleProvenance()
    {
        using var service = await Open();
        var config = Path.Combine(_dir, "config.json");
        await service.ExportConfigurationAsync(config);
        await service.ImportConfigurationAsync(config);
        var custom = await service.AddZoneAsync("低数值优先级");
        await service.SaveRuleAsync(ClassificationRule.Create("用户PDF", int.MinValue, custom, [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]));
        Assert.Equal(custom, Assert.Single(service.PreviewClassification([FileEntry.Create(Path.Combine(_dir,"a.pdf"), FileSystemEntryKind.File)])).TargetZoneId);
    }
    [Fact]
    public async Task RepeatedClassification_WithUnchangedResultsDoesNotWriteOrNotify()
    {
        using var service = await Open();
        var entry = FileEntry.Create(Path.Combine(_dir, "stable.pdf"), FileSystemEntryKind.File);
        await service.ApplyClassificationAsync([entry]);
        var original = Assert.Single(service.State.Memberships);
        var events = 0; service.ChangedDetailed += (_, _) => events++;
        await service.ApplyClassificationAsync([entry]);
        Assert.Equal(0, events);
        Assert.Equal(original, Assert.Single(service.State.Memberships));
    }
    [Fact]
    public async Task Restart_PreservesEditedDisabledAndDeletedBuiltInRulesAndGlobalSwitch()
    {
        using var service=await Open();
        var rule=service.State.Rules.First(r=>r.IsBuiltIn);
        var removed=service.State.Rules.Last(r=>r.IsBuiltIn);
        await service.SaveRuleAsync(ClassificationRule.Restore(rule.Id,"用户修改的默认规则",rule.Priority,false,rule.TargetZoneId,rule.Conditions,true));
        await service.DeleteRuleAsync(removed.Id);await service.SetAutoClassificationAsync(false);
        using var reopened=await Open();
        var restored=reopened.State.Rules.Single(r=>r.Id==rule.Id);
        Assert.False(restored.IsEnabled);Assert.Equal("用户修改的默认规则",restored.Name);Assert.True(restored.IsBuiltIn);
        Assert.DoesNotContain(reopened.State.Rules,r=>r.Id==removed.Id);Assert.False(reopened.State.Document.AutoClassify);
    }
    [Fact]
    public async Task ImportingRules_InvalidatesComputedMembershipsAndPreservesManual()
    {
        using var service = await Open();
        var manual = Path.Combine(_dir, "manual.pdf");
        await service.AssignFilesAsync([manual], service.State.Zones.First().Id);
        var config = Path.Combine(_dir, "before-custom.json"); await service.ExportConfigurationAsync(config);
        var custom = await service.AddZoneAsync("临时规则目标");
        await service.SaveRuleAsync(ClassificationRule.Create("PDF", 1, custom, [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, ".pdf")]));
        var entry = FileEntry.Create(Path.Combine(_dir, "automatic.pdf"), FileSystemEntryKind.File);
        await service.ApplyClassificationAsync([entry]);
        await service.ImportConfigurationAsync(config);
        Assert.Equal(NormalizedPath.From(manual), Assert.Single(service.State.Memberships).FilePath);
        await service.ApplyClassificationAsync([entry]);
        Assert.Equal(service.State.Zones.Single(z => z.Name == "文档").Id, service.State.Memberships.Single(m => m.FilePath == entry.Path).ZoneId);
    }
}
