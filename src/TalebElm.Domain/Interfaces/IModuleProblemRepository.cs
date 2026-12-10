using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface IModuleProblemRepository : IRepository<ModuleProblem>
{
    Task<IReadOnlyList<ModuleProblem>> GetByModuleAsync(Guid moduleId, CancellationToken ct = default);
    Task<int> CountRequiredAsync(Guid moduleId, CancellationToken ct = default);

    /// <summary>
    /// Whether another problem of the Module already uses <paramref name="order"/>.
    /// Pass the problem being updated as <paramref name="excludeProblemId"/> so it does not clash with itself.
    /// </summary>
    Task<bool> OrderExistsAsync(Guid moduleId, int order, Guid? excludeProblemId = null, CancellationToken ct = default);

    void Remove(ModuleProblem problem);
}
