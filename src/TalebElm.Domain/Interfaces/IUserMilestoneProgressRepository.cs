using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface IUserMilestoneProgressRepository : IRepository<UserMilestoneProgress>
{
    Task<UserMilestoneProgress?> GetByUserIdAndMilestoneIdAsync(Guid userId, Guid milestoneId, CancellationToken ct = default);
}
