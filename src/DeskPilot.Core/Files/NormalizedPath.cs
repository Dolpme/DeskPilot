namespace DeskPilot.Core.Files;

/// <summary>
/// Canonical absolute path identity for visual references. This type never performs file-system writes.
/// </summary>
public readonly struct NormalizedPath : IEquatable<NormalizedPath>
{
    public string Value
    {
        get;
    }

    private NormalizedPath(string value) => Value = value;

    public static NormalizedPath From(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("Path must be fully qualified.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath);

        if (!string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
        {
            fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return new NormalizedPath(fullPath);
    }

    public bool Equals(NormalizedPath other) =>
        StringComparer.OrdinalIgnoreCase.Equals(Value, other.Value);

    public override bool Equals(object? obj) => obj is NormalizedPath other && Equals(other);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value ?? string.Empty);

    public override string ToString() => Value;

    public static bool operator ==(NormalizedPath left, NormalizedPath right) => left.Equals(right);

    public static bool operator !=(NormalizedPath left, NormalizedPath right) => !left.Equals(right);
}
