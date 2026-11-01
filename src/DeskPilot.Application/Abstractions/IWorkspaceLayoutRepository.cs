using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Abstractions;

public interface IWorkspaceLayoutRepository
{
    Task SaveAsync(WorkspaceLayout layout, CancellationToken cancellationToken = default);
    Task<WorkspaceLayout?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkspaceLayout>> GetAllAsync(CancellationToken cancellationToken = default);
}
