using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Abstractions;

public interface IWorkbenchRepository
{
    Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(WorkbenchState state, CancellationToken cancellationToken = default);
    Task BackupAsync(string destination, CancellationToken cancellationToken = default);
    Task RestoreAsync(string source, CancellationToken cancellationToken = default);
    Task ExportConfigurationAsync(string destination, CancellationToken cancellationToken = default);
    Task ImportConfigurationAsync(string source, CancellationToken cancellationToken = default);
}
