using DeskPilot.Core.Files;

namespace DeskPilot.Application.Abstractions;

public interface IClassificationRuleRepository
{
    Task SaveAsync(ClassificationRule rule, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ClassificationRule>> GetAllAsync(CancellationToken cancellationToken = default);
}
