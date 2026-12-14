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

public class ModuleService(
    IUnitOfWork unitOfWork,
    IValidator<CreateModuleRequest> createValidator,
    IValidator<UpdateModuleRequest> updateValidator) : IModuleService
{
    public async Task<IReadOnlyList<ModuleResponse>> GetByTrackAsync(
        Guid trackId,
        CancellationToken ct = default)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(trackId, ct);
        if (track is null || track.Status != TrackStatus.Published)
        {
            throw new NotFoundException(
                $"Track with id '{trackId}' was not found.");
        }

        var modules = await unitOfWork.Modules.GetByTrackIdAsync(
            trackId, ct);

        return modules
            .OrderBy(module => module.Order)
            .Select(ToResponse)
            .ToList();
    }

    public async Task<ModuleResponse> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var module = await unitOfWork.Modules.GetByIdAsync(id, ct);

        if (module is null)
        {
            throw new NotFoundException(
                $"Module with id '{id}' was not found.");
        }

        return ToResponse(module);
    }

    public async Task<ModuleResponse> CreateAsync(
        Guid trackId,
        CreateModuleRequest request,
        CancellationToken ct = default)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);

        if (request.TrackId != trackId)
        {
            throw new DomainValidationException(
                "TrackId in request body must match the route trackId.");
        }

        var track = await unitOfWork.Tracks.GetByIdAsync(trackId, ct);
        if (track is null)
        {
            throw new NotFoundException(
                $"Track with id '{trackId}' was not found.");
        }

        var siblings = await unitOfWork.Modules.GetByTrackIdForUpdateAsync(trackId, ct);
        SiblingOrdering.PrepareInsert(siblings, request.Order);

        var module = new Module
        {
            TrackId = trackId,
            Title = request.Title.Trim(),
            Summary = request.Summary.Trim(),
            Order = request.Order
        };

        await unitOfWork.Modules.AddAsync(module, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(module);
    }

    public async Task<ModuleResponse> UpdateAsync(
        Guid id,
        UpdateModuleRequest request,
        CancellationToken ct = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);

        var module = await unitOfWork.Modules.GetByIdAsync(id, ct);
        if (module is null)
        {
            throw new NotFoundException(
                $"Module with id '{id}' was not found.");
        }

        if (request.TrackId != module.TrackId)
        {
            throw new DomainValidationException(
                "A module cannot be moved to another track.");
        }

        var siblings = await unitOfWork.Modules.GetByTrackIdForUpdateAsync(module.TrackId, ct);
        var tracked = siblings.SingleOrDefault(sibling => sibling.Id == id)
            ?? throw new NotFoundException($"Module with id '{id}' was not found.");

        tracked.Title = request.Title.Trim();
        tracked.Summary = request.Summary.Trim();

        if (request.Order != tracked.Order)
        {
            await SiblingOrdering.MoveAsync(unitOfWork, siblings, tracked, request.Order, ct);
        }
        else
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return ToResponse(tracked);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var module = await unitOfWork.Modules.GetByIdAsync(id, ct);
        if (module is null)
        {
            throw new NotFoundException(
                $"Module with id '{id}' was not found.");
        }

        var lessons = await unitOfWork.Lessons.GetByModuleIdAsync(id, ct);
        if (lessons.Count > 0)
        {
            throw new ConflictException("A module with lessons cannot be deleted.");
        }

        var exam = await unitOfWork.Exams.GetByModuleIdAsync(id, ct);
        if (exam is not null)
        {
            throw new ConflictException("A module with an exam cannot be deleted.");
        }

        if (await unitOfWork.UserProgresses.ExistsForModuleAsync(id, ct))
        {
            throw new ConflictException("A module with learner progress cannot be deleted.");
        }

        var siblings = (await unitOfWork.Modules.GetByTrackIdForUpdateAsync(module.TrackId, ct)).ToList();
        var tracked = siblings.SingleOrDefault(sibling => sibling.Id == id)
            ?? throw new NotFoundException($"Module with id '{id}' was not found.");

        var deletedOrder = tracked.Order;
        unitOfWork.Modules.Remove(tracked);
        siblings.Remove(tracked);
        SiblingOrdering.PrepareDelete(siblings, deletedOrder);

        await unitOfWork.SaveChangesAsync(ct);
    }

    private static ModuleResponse ToResponse(Module module)
        => new(
            module.Id,
            module.Title,
            module.Summary,
            module.Order,
            module.TrackId);
}
