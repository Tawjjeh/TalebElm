using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Ordering;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class LessonResourceService(
    IUnitOfWork unitOfWork,
    IValidator<CreateLessonResourceRequest> createValidator,
    IValidator<UpdateLessonResourceRequest> updateValidator) : ILessonResourceService
{
    public async Task<LessonResourceResponse> AddAsync(
        Guid lessonId,
        CreateLessonResourceRequest request,
        CancellationToken ct = default)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);

        var lesson = await unitOfWork.Lessons.GetByIdAsync(lessonId, ct);
        if (lesson is null)
            throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");

        var siblings = await unitOfWork.LessonResources.GetByLessonIdForUpdateAsync(lessonId, ct);
        SiblingOrdering.PrepareInsert(siblings, request.Order);

        var resource = new Resource
        {
            Title = request.Title.Trim(),
            Kind = ToResourceKind(request.Kind),
            Url = NormalizeOptional(request.Url),
            Citation = NormalizeOptional(request.Citation),
            Language = "en",
            Level = ResourceLevel.Beginner,
            Status = ResourceStatus.Approved
        };

        var lessonResource = new LessonResource
        {
            LessonId = lessonId,
            ResourceId = resource.Id,
            Resource = resource,
            Order = request.Order,
            Note = NormalizeOptional(request.Note)
        };

        await unitOfWork.Resources.AddAsync(resource, ct);
        await unitOfWork.LessonResources.AddAsync(lessonResource, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(lessonResource, resource);
    }

    public async Task<LessonResourceResponse> UpdateAsync(
        Guid lessonId,
        Guid resourceId,
        UpdateLessonResourceRequest request,
        CancellationToken ct = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);

        var lesson = await unitOfWork.Lessons.GetByIdAsync(lessonId, ct);
        if (lesson is null)
            throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");

        var siblings = await unitOfWork.LessonResources.GetByLessonIdForUpdateAsync(lessonId, ct);
        var target = siblings.SingleOrDefault(item => item.Id == resourceId)
            ?? throw new NotFoundException($"Lesson resource with id '{resourceId}' was not found for lesson '{lessonId}'.");

        target.Resource.Title = request.Title.Trim();
        target.Resource.Kind = ToResourceKind(request.Kind);
        target.Resource.Url = NormalizeOptional(request.Url);
        target.Resource.Citation = NormalizeOptional(request.Citation);
        target.Note = NormalizeOptional(request.Note);

        if (request.Order != target.Order)
        {
            await SiblingOrdering.MoveAsync(unitOfWork, siblings, target, request.Order, ct);
        }
        else
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return ToResponse(target, target.Resource);
    }

    public async Task RemoveAsync(Guid lessonId, Guid resourceId, CancellationToken ct = default)
    {
        var lesson = await unitOfWork.Lessons.GetByIdAsync(lessonId, ct);
        if (lesson is null)
            throw new NotFoundException($"Lesson with id '{lessonId}' was not found.");

        var siblings = (await unitOfWork.LessonResources.GetByLessonIdForUpdateAsync(lessonId, ct)).ToList();
        var target = siblings.SingleOrDefault(item => item.Id == resourceId)
            ?? throw new NotFoundException($"Lesson resource with id '{resourceId}' was not found for lesson '{lessonId}'.");

        var deletedOrder = target.Order;
        unitOfWork.LessonResources.Remove(target);
        siblings.Remove(target);
        SiblingOrdering.PrepareDelete(siblings, deletedOrder);

        await unitOfWork.SaveChangesAsync(ct);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ResourceKind ToResourceKind(LessonResourceKind kind) => kind switch
    {
        LessonResourceKind.Book => ResourceKind.Book,
        LessonResourceKind.Documentation => ResourceKind.Documentation,
        LessonResourceKind.Video => ResourceKind.Video,
        LessonResourceKind.Article => ResourceKind.Article,
        LessonResourceKind.Repository => ResourceKind.Repository,
        _ => ResourceKind.Other
    };

    private static LessonResourceKind ToLessonResourceKind(ResourceKind kind) => kind switch
    {
        ResourceKind.Book => LessonResourceKind.Book,
        ResourceKind.Documentation => LessonResourceKind.Documentation,
        ResourceKind.Video => LessonResourceKind.Video,
        ResourceKind.Article => LessonResourceKind.Article,
        ResourceKind.Repository => LessonResourceKind.Repository,
        _ => LessonResourceKind.Other
    };

    private static LessonResourceResponse ToResponse(LessonResource lessonResource, Resource resource)
        => new(
            lessonResource.Id,
            resource.Title,
            ToLessonResourceKind(resource.Kind),
            resource.Url,
            resource.Citation,
            lessonResource.Order);
}
