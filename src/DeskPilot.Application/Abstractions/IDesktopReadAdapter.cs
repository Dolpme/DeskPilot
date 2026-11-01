using DeskPilot.Core.Files;

namespace DeskPilot.Application.Abstractions;

/// <summary>
/// Read-only platform boundary for discovering desktop entries and opening a selected path.
/// No file mutation methods are intentionally exposed.
/// </summary>
public interface IDesktopReadAdapter
{
    Task<IReadOnlyList<FileEntry>> EnumerateDesktopEntriesAsync(CancellationToken cancellationToken = default);
    Task OpenAsync(NormalizedPath path, CancellationToken cancellationToken = default);
}
