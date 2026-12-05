namespace DeskPilot.Core.Files;

public enum FileSystemEntryKind
{
    Unknown = 0,
    File = 1,
    Directory = 2,
    Shortcut = 3
}

/// <summary>A read-only snapshot of file metadata used by the visual organizer.</summary>
public sealed record FileEntry(
    NormalizedPath Path,
    FileSystemEntryKind Kind,
    long? SizeBytes = null,
    DateTimeOffset? LastModifiedAt = null,
    string? StableIdentity = null)
{
    public string Name => System.IO.Path.GetFileName(Path.Value);

    public static FileEntry Create(
        string absolutePath,
        FileSystemEntryKind kind,
        long? sizeBytes = null,
        DateTimeOffset? lastModifiedAt = null,
        string? stableIdentity = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (sizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));
        }

        return new FileEntry(NormalizedPath.From(absolutePath), kind, sizeBytes, lastModifiedAt, stableIdentity);
    }
}
