using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class LessonService(IUnitOfWork unitOfWork, ICurrentUserService userService) : ILessonService
{
    public async Task<IReadOnlyList<LessonResponse>> GetByModuleAsync(Guid moduleId, CancellationToken ct = default)
    {
        var module = await unitOfWork.Modules.GetByIdAsync(moduleId, ct);

        if (module is null || !await IsPublishedTrackAsync(module.TrackId, ct))
        {
            throw new NotFoundException($"Module with id '{moduleId}' was not found.");
        }

        await EnsureUnlockedAsync(moduleId, ct);

        var lessons = await unitOfWork.Lessons.GetByModuleIdAsync(moduleId, ct);

        return lessons
            .OrderBy(lesson => lesson.Order)
            .Select(lesson => new LessonResponse(lesson.Id, lesson.Title, lesson.ModuleId))
            .ToList();
    }

    public async Task<LessonDetailResponse> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var lesson = await unitOfWork.Lessons.GetByIdAsync(id, ct);

        if (lesson is null)
        {
            throw new NotFoundException($"Lesson with id '{id}' was not found.");
        }

        var module = await unitOfWork.Modules.GetByIdAsync(lesson.ModuleId, ct);

        if (module is null || !await IsPublishedTrackAsync(module.TrackId, ct))
        {
            throw new NotFoundException($"Lesson with id '{id}' was not found.");
        }

        await EnsureUnlockedAsync(lesson.ModuleId, ct);

        var resources = await unitOfWork.LessonResources.GetByLessonIdAsync(id, ct);

        var resourceResponses = resources
            .OrderBy(resource => resource.Order)
            .Select(resource => new LessonResourceResponse(
                resource.Id,
                resource.Resource.Title,
                ToLessonResourceKind(resource.Resource.Kind),
                resource.Resource.Url,
                resource.Resource.Citation,
                resource.Order))
            .ToList();

        return new LessonDetailResponse(
            lesson.Id,
            lesson.ModuleId,
            lesson.Title,
            lesson.Content,
            lesson.Order,
            resourceResponses);
    }

    private async Task<bool> IsPublishedTrackAsync(Guid trackId, CancellationToken ct)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(trackId, ct);

        return track is { Status: TrackStatus.Published };
    }

    private static LessonResourceKind ToLessonResourceKind(ResourceKind kind) => kind switch
    {
        ResourceKind.Book => LessonResourceKind.Book,
        ResourceKind.Documentation => LessonResourceKind.Documentation,
        ResourceKind.Video => LessonResourceKind.Video,
        ResourceKind.Article => LessonResourceKind.Article,
        ResourceKind.Repository => LessonResourceKind.Repository,
        _ => LessonResourceKind.Other
    };

    private async Task EnsureUnlockedAsync(Guid moduleId, CancellationToken ct)
    {
        var userProgress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(CurrentUserId(), moduleId, ct);

        if (userProgress is not { IsUnlocked: true })
            throw new ForbiddenException("You are not allowed to access this module.");
    }

    private Guid CurrentUserId()
    {
        if (!Guid.TryParse(userService.UserId(), out var userId))
            throw new UnauthorizedException("An authenticated user is required.");

        return userId;
    }
}
