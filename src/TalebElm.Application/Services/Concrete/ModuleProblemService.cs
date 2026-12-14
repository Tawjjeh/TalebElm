using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class ModuleProblemService(IUnitOfWork uow) : IModuleProblemService
{
    public async Task<IReadOnlyList<ModuleProblemResponse>> GetForLearnerAsync(Guid userId, Guid moduleId, CancellationToken ct = default)
    {
        Module? module = await uow.Modules.GetByIdAsync(moduleId, ct)
            ?? throw new NotFoundException($"Module {moduleId} not found");

        Track? track = await uow.Tracks.GetByIdAsync(module.TrackId, ct);
        if (track is null || track.Status != TrackStatus.Published)
            throw new NotFoundException($"Module {moduleId} not found");

        UserProgress? userProgress = await uow.UserProgresses.GetByUserAndModuleAsync(userId, moduleId, ct);
        if (userProgress is null || !userProgress.IsUnlocked)
            throw new ForbiddenException($"Module '{moduleId}' is locked for this learner");

        IReadOnlyList<ModuleProblem> problems = await uow.ModuleProblems.GetByModuleAsync(moduleId, ct);
        IReadOnlyList<UserProblemCompletion> completions = await uow.UserProblemCompletions
            .GetByUserAndModuleAsync(userId, moduleId, ct);

        var completedIds = completions.Select(c => c.ModuleProblemId).ToHashSet();

        return [.. problems
            .OrderBy(p => p.Order)
            .Select(p => new ModuleProblemResponse(
                p.Id, p.Title, p.Kind, p.ExternalIdentifier,
                p.Rating, p.Order, p.IsRequired,
                IsCompleted: completedIds.Contains(p.Id)))];
    }
}
