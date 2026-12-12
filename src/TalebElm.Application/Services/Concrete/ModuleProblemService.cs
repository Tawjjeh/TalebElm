using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class ModuleProblemService(IUnitOfWork unitOfWork) : IModuleProblemService
{
    public async Task<IReadOnlyList<ModuleProblemResponse>> GetForModuleAsync(
        Guid moduleId,
        Guid userId,
        CancellationToken ct = default)
    {
        var module = await unitOfWork.Modules.GetByIdAsync(moduleId, ct);
        if (module is null)
            throw new NotFoundException($"Module with id '{moduleId}' was not found.");

        var track = await unitOfWork.Tracks.GetByIdAsync(module.TrackId, ct);
        if (track is not { Status: TrackStatus.Published })
            throw new NotFoundException($"Module with id '{moduleId}' was not found.");

        var progress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(userId, moduleId, ct);
        if (progress is not { IsUnlocked: true })
            throw new ForbiddenException("You are not allowed to access this module.");

        var problems = await unitOfWork.ModuleProblems.GetByModuleAsync(moduleId, ct);
        if (problems.Count == 0)
            return [];

        var completedProblemIds = await unitOfWork.UserProblemCompletions
            .GetCompletedProblemIdsForUserInModuleAsync(userId, moduleId, ct);

        return problems
            .OrderBy(p => p.Order)
            .Select(p => new ModuleProblemResponse(
                p.Id,
                p.Title,
                p.Kind,
                p.ExternalIdentifier,
                p.Rating,
                p.Order,
                p.IsRequired,
                completedProblemIds.Contains(p.Id)))
            .ToList();
    }
}
