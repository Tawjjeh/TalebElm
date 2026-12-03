using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class TrackEnrollmentService(IUnitOfWork unitOfWork) : ITrackEnrollmentService
{
    public async Task<EnrollmentResponse> EnrollAsync(Guid userId, Guid trackId, CancellationToken ct = default)
    {
        var user = await unitOfWork.Users.GetByIdAsync(userId, ct);
        if (user is null)
            throw new NotFoundException($"User with id '{userId}' was not found.");

        var track = await unitOfWork.Tracks.GetByIdAsync(trackId, ct);
        if (track is null)
            throw new NotFoundException($"Track with id '{trackId}' was not found.");

        if (track.Status != TrackStatus.Published)
            throw new ValidationException("Only published tracks can be enrolled in.");

        if (await unitOfWork.TrackEnrollments.ExistsAsync(userId, trackId, ct))
            throw new ConflictException("The user has already enrolled in this track.");

        var modules = await unitOfWork.Modules.GetByTrackIdAsync(trackId, ct);
        if (modules.Count == 0)
            throw new ValidationException("The track has no modules to enroll in.");

        var firstModule = modules.OrderBy(module => module.Order).First();

        var enrollment = new TrackEnrollment
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TrackId = trackId,
            EnrolledAt = DateTimeOffset.UtcNow
        };

        var progress = new UserProgress
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ModuleId = firstModule.Id,
            TrackId = firstModule.TrackId,
            IsUnlocked = true
        };

        await unitOfWork.TrackEnrollments.AddAsync(enrollment, ct);
        await unitOfWork.UserProgresses.AddAsync(progress, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new EnrollmentResponse(enrollment.Id, enrollment.TrackId, enrollment.EnrolledAt);
    }
}
