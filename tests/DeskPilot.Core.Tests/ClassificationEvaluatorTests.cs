using DeskPilot.Core.Files;

namespace DeskPilot.Core.Tests;

public sealed class ClassificationEvaluatorTests
{
    [Fact]
    public void Preview_ProposesVisualAssignmentForMatchingExtension()
    {
        var zone = DesktopZone.Create("Documents", 0, DateTimeOffset.UtcNow);
        var entry = FileEntry.Create(Path.Combine(Path.GetTempPath(), "report.pdf"), FileSystemEntryKind.File);
        var rule = ClassificationRule.Create(
            "PDF documents", 10, zone.Id,
            [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]);

        var result = ClassificationEvaluator.Preview([entry], [zone], [rule]).Single();

        Assert.Equal(ClassificationDisposition.Proposed, result.Disposition);
        Assert.Equal(zone.Id, result.TargetZoneId);
        Assert.Contains("original path remains unchanged", result.Explanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Preview_ManualMembershipTakesPrecedenceOverRules()
    {
        var manualZone = DesktopZone.Create("Manual", 0, DateTimeOffset.UtcNow);
        var ruleZone = DesktopZone.Create("Rule", 1, DateTimeOffset.UtcNow);
        var path = Path.Combine(Path.GetTempPath(), "drawing.dwg");
        var entry = FileEntry.Create(path, FileSystemEntryKind.File);
        var rule = ClassificationRule.Create(
            "CAD", 100, ruleZone.Id,
            [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, ".dwg")]);
        var membership = VisualMembership.Create(path, manualZone.Id, 12, 24, AssignmentSource.Manual, DateTimeOffset.UtcNow);

        var result = ClassificationEvaluator.Preview([entry], [manualZone, ruleZone], [rule], [membership]).Single();

        Assert.Equal(ClassificationDisposition.ManualAssignmentPreserved, result.Disposition);
        Assert.Equal(manualZone.Id, result.TargetZoneId);
        Assert.Null(result.MatchedRuleId);
    }

    [Fact]
    public void Preview_HigherPriorityRuleWins()
    {
        var lowZone = DesktopZone.Create("Low", 0, DateTimeOffset.UtcNow);
        var highZone = DesktopZone.Create("High", 1, DateTimeOffset.UtcNow);
        var entry = FileEntry.Create(Path.Combine(Path.GetTempPath(), "report.pdf"), FileSystemEntryKind.File);
        var low = ClassificationRule.Create("Low", 1, lowZone.Id,
            [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]);
        var high = ClassificationRule.Create("High", 10, highZone.Id,
            [ClassificationCondition.Create(ClassificationConditionType.FileNameContains, "report")]);

        var result = ClassificationEvaluator.Preview([entry], [lowZone, highZone], [low, high]).Single();

        Assert.Equal(highZone.Id, result.TargetZoneId);
        Assert.Equal(high.Id, result.MatchedRuleId);
    }

    [Fact]
    public void Preview_UsesAndSemanticsAndSupportsFilenameWildcard()
    {
        var zone = DesktopZone.Create("Reports", 0, DateTimeOffset.UtcNow);
        var matching = FileEntry.Create(Path.Combine(Path.GetTempPath(), "monthly-report.pdf"), FileSystemEntryKind.File);
        var nonMatching = FileEntry.Create(Path.Combine(Path.GetTempPath(), "monthly-photo.pdf"), FileSystemEntryKind.File);
        var rule = ClassificationRule.Create(
            "Monthly reports", 5, zone.Id,
            [
                ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf"),
                ClassificationCondition.Create(ClassificationConditionType.FileNameWildcard, "monthly-report.*")
            ]);

        var results = ClassificationEvaluator.Preview([matching, nonMatching], [zone], [rule]);

        Assert.Equal(ClassificationDisposition.Proposed, results[0].Disposition);
        Assert.Equal(ClassificationDisposition.Unmatched, results[1].Disposition);
    }

    [Fact]
    public void Preview_DoesNotMatchRulesForUnknownZones()
    {
        var zone = DesktopZone.Create("Known", 0, DateTimeOffset.UtcNow);
        var unknownZoneId = Guid.NewGuid();
        var entry = FileEntry.Create(Path.Combine(Path.GetTempPath(), "report.pdf"), FileSystemEntryKind.File);
        var rule = ClassificationRule.Create("Orphan", 10, unknownZoneId,
            [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")]);

        var result = ClassificationEvaluator.Preview([entry], [zone], [rule]).Single();

        Assert.Equal(ClassificationDisposition.Unmatched, result.Disposition);
    }
}
