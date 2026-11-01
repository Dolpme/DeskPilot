namespace DeskPilot.Core.Files;

public sealed record DesktopZone(
    Guid Id,
    string Name,
    int SortOrder,
    bool IsVisible,
    DateTimeOffset CreatedAt)
{
    public static DesktopZone Create(string name, int sortOrder, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new DesktopZone(Guid.NewGuid(), name.Trim(), sortOrder, true, createdAt);
    }
}
