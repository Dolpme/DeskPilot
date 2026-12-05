using System.Text.RegularExpressions;

namespace DeskPilot.Core.Files;

public enum ClassificationConditionType
{
    ExtensionEquals = 0,
    FileNameContains = 1,
    FileNameWildcard = 2,
    EntryKindEquals = 3
}

public sealed record ClassificationCondition(ClassificationConditionType Type, string Value)
{
    public static ClassificationCondition Create(ClassificationConditionType type, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        if (value.Length > 128)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Condition values are limited to 128 characters.");
        }

        return new ClassificationCondition(type, value.Trim());
    }
}

public sealed class ClassificationRule
{
    public Guid Id
    {
        get;
    }
    public string Name
    {
        get;
    }
    public int Priority
    {
        get;
    }
    public bool IsEnabled
    {
        get;
    }
    public Guid TargetZoneId
    {
        get;
    }
    public IReadOnlyList<ClassificationCondition> Conditions
    {
        get;
    }
    public bool IsBuiltIn { get; }

    private ClassificationRule(
        Guid id,
        string name,
        int priority,
        bool isEnabled,
        Guid targetZoneId,
        IReadOnlyList<ClassificationCondition> conditions, bool isBuiltIn)
    {
        Id = id;
        Name = name;
        Priority = priority;
        IsEnabled = isEnabled;
        TargetZoneId = targetZoneId;
        Conditions = conditions;
        IsBuiltIn = isBuiltIn;
    }

    public static ClassificationRule Create(
        string name,
        int priority,
        Guid targetZoneId,
        IEnumerable<ClassificationCondition> conditions,
        bool isEnabled = true,
        Guid? id = null, bool isBuiltIn = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(conditions);
        if (targetZoneId == Guid.Empty)
        {
            throw new ArgumentException("Target zone id cannot be empty.", nameof(targetZoneId));
        }

        if (id == Guid.Empty)
        {
            throw new ArgumentException("Rule id cannot be empty.", nameof(id));
        }

        var conditionArray = conditions.ToArray();
        if (conditionArray.Any(condition => condition is null))
        {
            throw new ArgumentException("Conditions cannot contain null values.", nameof(conditions));
        }

        if (conditionArray.Length == 0)
        {
            throw new ArgumentException("A classification rule must contain at least one condition.", nameof(conditions));
        }

        return new ClassificationRule(id ?? Guid.NewGuid(), name.Trim(), priority, isEnabled, targetZoneId, conditionArray, isBuiltIn);
    }

    public static ClassificationRule Restore(
        Guid id,
        string name,
        int priority,
        bool isEnabled,
        Guid targetZoneId,
        IEnumerable<ClassificationCondition> conditions, bool isBuiltIn = false) =>
        Create(name, priority, targetZoneId, conditions, isEnabled, id, isBuiltIn);

    public bool Matches(FileEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Conditions.All(condition => MatchesCondition(condition, entry));
    }

    private static bool MatchesCondition(ClassificationCondition condition, FileEntry entry)
    {
        return condition.Type switch
        {
            ClassificationConditionType.ExtensionEquals =>
                string.Equals(NormalizeExtension(condition.Value), Path.GetExtension(entry.Name), StringComparison.OrdinalIgnoreCase),
            ClassificationConditionType.FileNameContains =>
                entry.Name.Contains(condition.Value, StringComparison.OrdinalIgnoreCase),
            ClassificationConditionType.FileNameWildcard => MatchesWildcard(condition.Value, entry.Name),
            ClassificationConditionType.EntryKindEquals =>
                Enum.TryParse<FileSystemEntryKind>(condition.Value, true, out var kind) && entry.Kind == kind,
            _ => false
        };
    }

    private static string NormalizeExtension(string value) => value.StartsWith('.') ? value : $".{value}";

    private static bool MatchesWildcard(string pattern, string fileName)
    {
        var regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(
            fileName,
            regexPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
            TimeSpan.FromMilliseconds(100));
    }
}

public enum ClassificationDisposition
{
    Proposed = 0,
    ManualAssignmentPreserved = 1,
    Unmatched = 2
}

public sealed record ClassificationPreviewItem(
    FileEntry Entry,
    ClassificationDisposition Disposition,
    Guid? TargetZoneId,
    Guid? MatchedRuleId,
    string Explanation);

public static class ClassificationEvaluator
{
    /// <summary>
    /// Evaluates rules and returns visual suggestions only. It never calls file-system mutation APIs.
    /// All conditions within a rule are combined with AND. Higher priority wins.
    /// </summary>
    public static IReadOnlyList<ClassificationPreviewItem> Preview(
        IEnumerable<FileEntry> entries,
        IEnumerable<DesktopZone> zones,
        IEnumerable<ClassificationRule> rules,
        IEnumerable<VisualMembership>? existingMemberships = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentNullException.ThrowIfNull(rules);

        var validZoneIds = zones.Select(zone => zone.Id).ToHashSet();
        var manualMemberships = (existingMemberships ?? [])
            .Where(item => item.Source == AssignmentSource.Manual)
            .GroupBy(item => item.FilePath)
            .ToDictionary(group => group.Key, group => group.First());
        var orderedRules = rules
            .Where(rule => rule.IsEnabled && validZoneIds.Contains(rule.TargetZoneId))
            .OrderBy(rule => rule.IsBuiltIn)
            .ThenByDescending(rule => rule.Priority)
            .ThenBy(rule => rule.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var results = new List<ClassificationPreviewItem>();
        foreach (var entry in entries)
        {
            if (manualMemberships.TryGetValue(entry.Path, out var manual))
            {
                if (validZoneIds.Contains(manual.ZoneId))
                {
                    results.Add(new ClassificationPreviewItem(
                        entry,
                        ClassificationDisposition.ManualAssignmentPreserved,
                        manual.ZoneId,
                        null,
                        "Existing manual visual assignment has precedence."));
                }
                else
                {
                    results.Add(new ClassificationPreviewItem(
                        entry,
                        ClassificationDisposition.Unmatched,
                        null,
                        null,
                        "Manual assignment references a missing zone; review it before applying automatic rules."));
                }

                continue;
            }

            var match = orderedRules.FirstOrDefault(rule => rule.Matches(entry));
            if (match is null)
            {
                results.Add(new ClassificationPreviewItem(
                    entry,
                    ClassificationDisposition.Unmatched,
                    null,
                    null,
                    "No enabled rule matched this entry."));
                continue;
            }

            results.Add(new ClassificationPreviewItem(
                entry,
                ClassificationDisposition.Proposed,
                match.TargetZoneId,
                match.Id,
                "Proposed visual assignment only; original path remains unchanged."));
        }

        return results;
    }
}
