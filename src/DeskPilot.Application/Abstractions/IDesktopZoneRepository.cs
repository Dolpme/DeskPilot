using DeskPilot.Core.Files;

namespace DeskPilot.Application.Abstractions;

public interface IDesktopZoneRepository
{
    Task SaveAsync(DesktopZone zone, CancellationToken cancellationToken = default);
    Task<DesktopZone?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DesktopZone>> GetAllAsync(CancellationToken cancellationToken = default);
}
