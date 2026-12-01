using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class ProjectMilestoneRepository(AppDbContext context) : IProjectMilestoneRepository
{
    public async Task<ProjectMilestone?> GetWithProjectAsync(Guid milestoneId, CancellationToken ct = default)
        => await context.ProjectMilestones
            .Include(m => m.Project)
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == milestoneId, ct);

    public async Task<ProjectMilestone?> GetByOrderAsync(Guid projectId, int order, CancellationToken ct = default)
        => await context.ProjectMilestones
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.Order == order, ct);
}
