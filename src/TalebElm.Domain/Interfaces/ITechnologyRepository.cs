using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface ITechnologyRepository : IRepository<Technology>
{
    Task<IReadOnlyList<Technology>> GetByParentIdAsync(Guid? parentId, CancellationToken ct = default);

    Task<Technology?> GetBySlugPathAsync(IReadOnlyList<string> slugs, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, int>> GetChildCountsAsync(
        IReadOnlyCollection<Guid> parentIds,
        CancellationToken ct = default);

    Task<bool> ExistsSlugAsync(
        Guid? parentId,
        string slug,
        Guid? excludeId = null,
        CancellationToken ct = default);

    Task<bool> ExistsOrderAsync(
        Guid? parentId,
        int order,
        Guid? excludeId = null,
        CancellationToken ct = default);

    Task<bool> HasChildrenAsync(Guid id, CancellationToken ct = default);

    void Remove(Technology entity);
}
