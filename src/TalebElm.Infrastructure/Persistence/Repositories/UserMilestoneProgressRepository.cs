using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class UserMilestoneProgressRepository(AppDbContext context) : IUserMilestoneProgressRepository
{
    public async Task<UserMilestoneProgress?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.UserMilestoneProgresses.FirstOrDefaultAsync(lesson => lesson.Id == id, ct);

    public async Task<IReadOnlyList<UserMilestoneProgress>> GetAllAsync(CancellationToken ct = default)
        => await context.UserMilestoneProgresses.AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(UserMilestoneProgress entity, CancellationToken ct = default)
        => await context.UserMilestoneProgresses.AddAsync(entity, ct);

    public async Task<UserMilestoneProgress?> GetByUserIdAndMilestoneIdAsync(Guid userId, Guid milestoneId, CancellationToken ct = default)
        => await context.UserMilestoneProgresses
            .FirstOrDefaultAsync(p => p.UserId == userId && p.MilestoneId == milestoneId, ct);
}
