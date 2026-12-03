using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class UserProgressService : IUserProgressService
{
    private readonly IUnitOfWork _unitOfWork;

    public UserProgressService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<IReadOnlyList<ProgressResponse>> GetMyProgressAsync(Guid userId, CancellationToken ct = default)
    {
        var progress = await _unitOfWork.UserProgresses.GetAllAsync(ct);
        var counts = await GetRequiredProblemCountsAsync(userId, ct);

        return progress
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.Module?.Order ?? int.MaxValue)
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
}
