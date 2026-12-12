using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Ordering;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;

namespace TalebElm.Application.Services.Concrete;

public class LessonService(
    IUnitOfWork unitOfWork,
    ICurrentUserService userService,
    IValidator<CreateLessonRequest> createValidator,
    IValidator<UpdateLessonRequest> updateValidator) : ILessonService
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

        return ToDetailResponse(lesson, resources);
    }

    public async Task<LessonDetailResponse> CreateAsync(CreateLessonRequest request, CancellationToken ct = default)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);

        var module = await unitOfWork.Modules.GetByIdAsync(request.ModuleId, ct);
        if (module is null)
        {
            throw new NotFoundException($"Module with id '{request.ModuleId}' was not found.");
        }

        var siblings = await unitOfWork.Lessons.GetByModuleIdForUpdateAsync(request.ModuleId, ct);
        SiblingOrdering.PrepareInsert(siblings, request.Order);

        var lesson = new Lesson
        {
            ModuleId = request.ModuleId,
            Title = request.Title.Trim(),
            Content = request.Content.Trim(),
            Order = request.Order,
            Type = request.Type
        };

        await unitOfWork.Lessons.AddAsync(lesson, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToDetailResponse(lesson, []);
    }

    public async Task<LessonDetailResponse> UpdateAsync(
        Guid lessonId,
        UpdateLessonRequest request,
        CancellationToken ct = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);

        var lesson = await unitOfWork.Lessons.GetByIdAsync(lessonId, ct);
        if (lesson is null)
        {
            throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");
        }

        if (request.ModuleId != lesson.ModuleId)
        {
            throw new DomainValidationException("Moving a lesson to another module is not supported.");
        }

        var module = await unitOfWork.Modules.GetByIdAsync(lesson.ModuleId, ct);
        if (module is null)
        {
            throw new NotFoundException($"Module with id '{lesson.ModuleId}' was not found.");
        }

        var siblings = await unitOfWork.Lessons.GetByModuleIdForUpdateAsync(lesson.ModuleId, ct);
        var trackedLesson = siblings.SingleOrDefault(sibling => sibling.Id == lessonId)
            ?? throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");

        trackedLesson.Title = request.Title.Trim();
        trackedLesson.Content = request.Content.Trim();
        trackedLesson.Type = request.Type;

        if (request.Order != trackedLesson.Order)
        {
            await SiblingOrdering.MoveAsync(unitOfWork, siblings, trackedLesson, request.Order, ct);
        }
        else
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        var resources = await unitOfWork.LessonResources.GetByLessonIdAsync(trackedLesson.Id, ct);
        return ToDetailResponse(trackedLesson, resources);
    }

    public async Task DeleteAsync(Guid lessonId, CancellationToken ct = default)
    {
        var lesson = await unitOfWork.Lessons.GetByIdAsync(lessonId, ct);
        if (lesson is null)
        {
            throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");
        }

        var siblings = (await unitOfWork.Lessons.GetByModuleIdForUpdateAsync(lesson.ModuleId, ct)).ToList();
        var trackedLesson = siblings.SingleOrDefault(sibling => sibling.Id == lessonId)
            ?? throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");

        var deletedOrder = trackedLesson.Order;
        var lessonResources = await unitOfWork.LessonResources.GetByLessonIdForUpdateAsync(lessonId, ct);
        if (lessonResources.Count > 0)
        {
            unitOfWork.LessonResources.RemoveRange(lessonResources);
        }

        unitOfWork.Lessons.Remove(trackedLesson);
        siblings.Remove(trackedLesson);
        SiblingOrdering.PrepareDelete(siblings, deletedOrder);

        await unitOfWork.SaveChangesAsync(ct);
    }

    private static LessonDetailResponse ToDetailResponse(Lesson lesson, IReadOnlyList<LessonResource> resources)
    {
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
            resourceResponses,
            lesson.Type);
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
