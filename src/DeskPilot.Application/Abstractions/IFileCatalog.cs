using DeskPilot.Core.Files;

namespace DeskPilot.Application.Abstractions;

public sealed record CatalogResult(FileEntry[] Entries, string[] Warnings);
public interface IFileCatalog
{
    Task<CatalogResult> EnumerateAsync(string? directory = null, CancellationToken cancellationToken = default);
    FileEntry Inspect(string path);
    Task OpenAsync(string path, CancellationToken cancellationToken = default);
    Task RevealAsync(string path, CancellationToken cancellationToken = default);
}
