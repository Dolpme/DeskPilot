using DeskPilot.Core.Files;

namespace DeskPilot.Application.Abstractions;

public interface IVisualMembershipRepository
{
    Task SaveAsync(VisualMembership membership, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<VisualMembership>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(NormalizedPath path, CancellationToken cancellationToken = default);
}
