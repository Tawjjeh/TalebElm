using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface IProjectMilestoneRepository
{
    Task<ProjectMilestone?> GetWithProjectAsync(Guid milestoneId, CancellationToken ct = default);
    Task<ProjectMilestone?> GetByOrderAsync(Guid projectId, int order, CancellationToken ct = default);
}
