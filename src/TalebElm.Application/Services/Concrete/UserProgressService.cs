using Microsoft.Extensions.Logging;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class UserProgressService : IUserProgressService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<UserProgressService>? _logger;

    public UserProgressService(IUnitOfWork unitOfWork, ILogger<UserProgressService>? logger = null)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ProgressResponse>> GetMyProgressAsync(Guid userId, CancellationToken ct = default)
    {
        var progress = await _unitOfWork.UserProgresses.GetByUserAsync(userId, ct);
        var counts = await GetRequiredProblemCountsAsync(userId, ct);

        return progress
            .Select(p => ToResponse(p, counts))
            .ToList();
    }

    public async Task<IReadOnlyList<ProgressResponse>> GetByTrackAsync(Guid userId, Guid trackId, CancellationToken ct = default)
    {
        var track = await _unitOfWork.Tracks.GetByIdAsync(trackId, ct);
        if (track is null)
            throw new NotFoundException("Track not found.");

        var progress = await _unitOfWork.UserProgresses.GetByUserAndTrackAsync(userId, trackId, ct);
        var counts = await GetRequiredProblemCountsAsync(userId, ct);

        return progress
            .Select(p => ToResponse(p, counts))
            .ToList();
    }

    private async Task<IReadOnlyDictionary<Guid, (int Total, int Completed)>> GetRequiredProblemCountsAsync(
        Guid userId, CancellationToken ct)
    {
        var problems = await _unitOfWork.ModuleProblems.GetAllAsync(ct);
        var completions = await _unitOfWork.UserProblemCompletions.GetAllAsync(ct);

        var completedProblemIds = completions
            .Where(c => c.UserId == userId)
            .Select(c => c.ModuleProblemId)
            .ToHashSet();

        return problems
            .Where(p => p.IsRequired)
            .GroupBy(p => p.ModuleId)
            .ToDictionary(
                g => g.Key,
                g => (Total: g.Count(), Completed: g.Count(p => completedProblemIds.Contains(p.Id))));
    }

    private static ProgressResponse ToResponse(
        UserProgress p,
        IReadOnlyDictionary<Guid, (int Total, int Completed)> counts)
    {
        var (total, completed) = counts.TryGetValue(p.ModuleId, out var c) ? c : (0, 0);
        return new ProgressResponse(p.ModuleId, p.IsUnlocked, p.PassedExam, p.Score, total, completed);
    }

    public async Task<ProgressResponse> AdminUnlockAsync(Guid adminId, AdminUnlockModuleRequest request, CancellationToken ct = default)
    {
        var learner = await _unitOfWork.Users.GetByIdAsync(request.LearnerId, ct);
        if (learner is null || learner.Role != UserRole.Student)
            throw new NotFoundException($"Learner with id '{request.LearnerId}' was not found.");

        var module = await _unitOfWork.Modules.GetByIdAsync(request.ModuleId, ct);
        if (module is null)
            throw new NotFoundException($"Module with id '{request.ModuleId}' was not found.");

        var progress = await _unitOfWork.UserProgresses.GetByUserAndModuleAsync(request.LearnerId, request.ModuleId, ct);

        string outcome;
        if (progress is null)
        {
            if (!await _unitOfWork.TrackEnrollments.ExistsAsync(request.LearnerId, module.TrackId, ct))
            {
                await _unitOfWork.TrackEnrollments.AddAsync(
                    new TrackEnrollment
                    {
                        Id = Guid.NewGuid(),
                        UserId = request.LearnerId,
                        TrackId = module.TrackId,
                        EnrolledAt = DateTimeOffset.UtcNow
                    },
                    ct);
            }

            progress = new UserProgress
            {
                UserId = request.LearnerId,
                ModuleId = request.ModuleId,
                TrackId = module.TrackId,
                IsUnlocked = true,
                PassedExam = false,
                Score = 0
            };
            await _unitOfWork.UserProgresses.AddAsync(progress, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            outcome = "created";
        }
        else if (!progress.IsUnlocked)
        {
            // Unlock in place: Score, PassedExam, and CompletedRequiredProblems stay untouched.
            progress.IsUnlocked = true;
            await _unitOfWork.SaveChangesAsync(ct);
            outcome = "unlocked";
        }
        else
        {
            outcome = "already-unlocked";
        }

        // Audit event: identifiers only, no PII (no names or emails).
        _logger?.LogInformation(
            "Admin manual module unlock: admin {AdminId} learner {LearnerId} module {ModuleId} outcome {Outcome}",
            adminId, request.LearnerId, request.ModuleId, outcome);
        var counts = await GetRequiredProblemCountsAsync(request.LearnerId, ct);
        return ToResponse(progress, counts);
    }
}
