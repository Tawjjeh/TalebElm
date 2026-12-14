using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface IUserProblemCompletionRepository : IRepository<UserProblemCompletion>
{
    Task<UserProblemCompletion?> GetByUserAndProblemAsync(Guid userId, Guid moduleProblemId, CancellationToken ct = default);
    Task<int> CountForUserInModuleAsync(Guid userId, Guid moduleId, CancellationToken ct = default);

    /// <summary>
    /// Counts the distinct required problems of the Module the learner has completed.
    /// Optional problems are ignored.
    /// </summary>
    Task<int> CountRequiredCompletedAsync(Guid userId, Guid moduleId, CancellationToken ct = default);

    Task<IReadOnlyList<UserProblemCompletion>> GetByUserAndModuleAsync(Guid userId, Guid moduleId, CancellationToken ct = default);
}
