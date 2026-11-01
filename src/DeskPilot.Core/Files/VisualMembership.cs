namespace DeskPilot.Core.Files;

public enum AssignmentSource
{
    Manual = 0,
    ClassificationRule = 1
}

/// <summary>
/// Maps an existing path to a visual zone. It is not a file-system operation.
/// </summary>
public sealed record VisualMembership(
    NormalizedPath FilePath,
    Guid ZoneId,
    double X,
    double Y,
    AssignmentSource Source,
    DateTimeOffset UpdatedAt)
{
    public static VisualMembership Create(
        string absolutePath,
        Guid zoneId,
        double x,
        double y,
        AssignmentSource source,
        DateTimeOffset updatedAt)
    {
        if (zoneId == Guid.Empty)
        {
            throw new ArgumentException("Zone id cannot be empty.", nameof(zoneId));
        }

        if (!Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(nameof(source));
        }

        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Visual coordinates must be finite numbers.");
        }

        return new VisualMembership(NormalizedPath.From(absolutePath), zoneId, x, y, source, updatedAt);
    }
}
