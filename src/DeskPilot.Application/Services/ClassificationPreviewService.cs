using DeskPilot.Core.Files;

namespace DeskPilot.Application.Services;

public sealed class ClassificationPreviewService
{
    public IReadOnlyList<ClassificationPreviewItem> Preview(
        IEnumerable<FileEntry> entries,
        IEnumerable<DesktopZone> zones,
        IEnumerable<ClassificationRule> rules,
        IEnumerable<VisualMembership>? existingMemberships = null) =>
        ClassificationEvaluator.Preview(entries, zones, rules, existingMemberships);
}
