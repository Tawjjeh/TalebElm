using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface ILessonResourceService
{
    Task<LessonResourceResponse> AddAsync(Guid lessonId, CreateLessonResourceRequest request, CancellationToken ct = default);
    Task<LessonResourceResponse> UpdateAsync(Guid lessonId, Guid resourceId, UpdateLessonResourceRequest request, CancellationToken ct = default);
    Task RemoveAsync(Guid lessonId, Guid resourceId, CancellationToken ct = default);
}
