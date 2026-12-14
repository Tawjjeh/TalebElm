using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Interfaces;
using DomainConflictException = TalebElm.Domain.Exceptions.ConflictException;
using DomainNotFoundException = TalebElm.Domain.Exceptions.NotFoundException;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;

namespace TalebElm.Application.Services.Concrete;

public class TrackService(
    IUnitOfWork unitOfWork,
    IValidator<CreateTrackRequest> validator,
    IValidator<UpdateTrackRequest> updateValidator) : ITrackService
{
    public async Task<IReadOnlyList<TrackResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var tracks = await unitOfWork.Tracks.GetAllAsync(cancellationToken);

        if (tracks.Count == 0)
            return [];

        return tracks
            .Select(track => new TrackResponse(
                track.Id,
                track.Name,
                track.Description,
                (int)track.Status))
            .ToList();
    }

    public async Task<TrackResponse> CreateAsync(CreateTrackRequest request, CancellationToken cancellationToken = default)
    {
        var validationResult = await validator.ValidateAsync(request, cancellationToken);

        if (!validationResult.IsValid)
            throw new ValidationException(validationResult.Errors);

        var track = new Track
        {
            Name = request.Name,
            Description = request.Description,
            Status = TrackStatus.Draft
        };

        await unitOfWork.Tracks.AddAsync(track, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new TrackResponse(
            track.Id,
            track.Name,
            track.Description,
            (int)track.Status);
    }

    public async Task<PagedTracksResponse> GetPagedAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
            throw new TalebElm.Domain.Exceptions.ValidationException("Page must be greater than or equal to 1.");

        if (pageSize < 1 || pageSize > 100)
            throw new TalebElm.Domain.Exceptions.ValidationException("PageSize must be between 1 and 100.");

        var (tracks, totalCount) = await unitOfWork.Tracks.GetPagedAsync(page, pageSize, publishedOnly: true, cancellationToken);

        var items = tracks
            .Select(t => new TrackResponse(t.Id, t.Name, t.Description, (int)t.Status))
            .ToList();

        return new PagedTracksResponse(items, page, pageSize, totalCount);
    }

    public async Task<TrackDetailResponse> GetByIdAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(trackId, cancellationToken);

        if (track is null || track.Status != TrackStatus.Published)
            throw new TalebElm.Domain.Exceptions.NotFoundException($"Track with id '{trackId}' was not found.");

        var modules = await unitOfWork.Modules.GetByTrackIdAsync(trackId, cancellationToken);

        return new TrackDetailResponse(
            track.Id,
            track.Name,
            track.Description,
            (int)track.Status,
            modules
                .OrderBy(module => module.Order)
                .Select(module => new ModuleResponse(
                    module.Id,
                    module.Title,
                    module.Summary,
                    module.Order,
                    module.TrackId))
                .ToList());
    }

    public async Task<TrackResponse> UpdateAsync(
        Guid id,
        UpdateTrackRequest request,
        CancellationToken cancellationToken = default)
    {
        var validationResult = await updateValidator.ValidateAsync(request, cancellationToken);

        if (!validationResult.IsValid)
            throw new ValidationException(validationResult.Errors);

        var track = await unitOfWork.Tracks.GetByIdAsync(id, cancellationToken);
        if (track is null)
            throw new DomainNotFoundException($"Track with id '{id}' was not found.");

        if (track.Status != TrackStatus.Draft)
            throw new DomainValidationException("Only draft tracks can be edited.");

        track.Name = request.Name;
        track.Description = request.Description;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new TrackResponse(
            track.Id,
            track.Name,
            track.Description,
            (int)track.Status);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(id, cancellationToken);
        if (track is null)
            throw new DomainNotFoundException($"Track with id '{id}' was not found.");

        var modules = await unitOfWork.Modules.GetByTrackIdAsync(id, cancellationToken);
        if (modules.Count > 0)
            throw new DomainConflictException("A track with modules cannot be deleted.");

        if (await unitOfWork.TrackEnrollments.ExistsForTrackAsync(id, cancellationToken))
            throw new DomainConflictException("A track with enrollments cannot be deleted.");

        if (await unitOfWork.UserProgresses.ExistsForTrackAsync(id, cancellationToken))
            throw new DomainConflictException("A track with learner progress cannot be deleted.");

        unitOfWork.Tracks.Remove(track);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task PublishAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(id, cancellationToken);
        if (track is null)
            throw new DomainNotFoundException($"Track with id '{id}' was not found.");

        if (track.Status == TrackStatus.Draft)
        {
            var modules = await unitOfWork.Modules.GetByTrackIdAsync(id, cancellationToken);
            if (modules.Count == 0)
                throw new DomainValidationException(
                    "A track must contain at least one module before publishing.");
        }
        else if (track.Status != TrackStatus.Archived)
        {
            throw new DomainValidationException(
                "The track cannot be published from its current status.");
        }

        track.Status = TrackStatus.Published;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var track = await unitOfWork.Tracks.GetByIdAsync(id, cancellationToken);
        if (track is null)
            throw new DomainNotFoundException($"Track with id '{id}' was not found.");

        if (track.Status != TrackStatus.Published)
            throw new DomainValidationException("Only published tracks can be archived.");

        track.Status = TrackStatus.Archived;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
