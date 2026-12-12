using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface ILessonResourceRepository : IRepository<LessonResource>
{
    Task<IReadOnlyList<LessonResource>> GetByLessonIdAsync(Guid lessonId, CancellationToken ct = default);
    Task<IReadOnlyList<LessonResource>> GetByLessonIdForUpdateAsync(Guid lessonId, CancellationToken ct = default);
    void RemoveRange(IEnumerable<LessonResource> entities);
}
