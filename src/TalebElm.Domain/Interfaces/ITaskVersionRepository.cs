using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface ITaskVersionRepository : IRepository<TaskVersion>
{
    Task<IReadOnlyList<TaskVersion>> GetByTaskIdAsync(Guid taskId, CancellationToken ct = default);
    Task<TaskVersion?> GetByIdForTaskAsync(Guid taskId, Guid versionId, CancellationToken ct = default);
    Task<bool> ExistsActiveForTaskAsync(Guid taskId, Guid? excludeVersionId = null, CancellationToken ct = default);
    Task<bool> ExistsVersionTagAsync(Guid taskId, string versionTag, Guid? excludeVersionId = null, CancellationToken ct = default);
}
