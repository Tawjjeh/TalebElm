using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces
{
    public interface IUserProgressRepository : IRepository<UserProgress>
    {
        Task<IReadOnlyList<UserProgress>> GetByUserAsync(Guid userId, CancellationToken ct = default);
        Task<UserProgress?> GetByUserAndModuleAsync(Guid userId, Guid moduleId, CancellationToken ct = default);
        Task<IReadOnlyList<UserProgress>> GetByUserAndTrackAsync(Guid userId, Guid trackId, CancellationToken ct = default);
        Task<bool> ExistsForTrackAsync(Guid trackId, CancellationToken ct = default);
        Task<bool> ExistsForModuleAsync(Guid moduleId, CancellationToken ct = default);
    }
}
