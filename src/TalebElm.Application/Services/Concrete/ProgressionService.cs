using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Application.Services.Concrete;

public class ProgressionService(IUnitOfWork unitOfWork) : IProgressionService
{
    public async Task<bool> TryUnlockNextModuleAsync(Guid userId, Guid moduleId, CancellationToken ct = default)
    {
        var module = await unitOfWork.Modules.GetByIdAsync(moduleId, ct)
            ?? throw new NotFoundException($"Module {moduleId} was not found.");

        var progress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(userId, moduleId, ct)
            ?? throw new NotFoundException($"Progress for learner {userId} was not found.");

        // A locked module never unlocks its successor.
        if (!progress.IsUnlocked)
            throw new ForbiddenException($"Module {moduleId} is locked for learner {userId}.");

        // 1) hasExam / hasReq
        var hasExam = await unitOfWork.Exams.GetByModuleIdAsync(moduleId, ct) is not null;
        var requiredCount = await unitOfWork.ModuleProblems.CountRequiredAsync(moduleId, ct);
        var hasReq = requiredCount > 0;

        // 2) Sticky flag
        if (hasReq && !progress.CompletedRequiredProblems)
        {
            var completed = await unitOfWork.UserProblemCompletions
                .CountRequiredCompletedAsync(userId, moduleId, ct);

            if (completed >= requiredCount)
                progress.CompletedRequiredProblems = true;
        }

        // 3) The dual gate
        var examGate = !hasExam || progress.PassedExam;
        var problemGate = !hasReq || progress.CompletedRequiredProblems;

        if (!((hasExam || hasReq) && examGate && problemGate))
            return false;

        // 4) Next Module
        var next = await unitOfWork.Modules.GetNextModuleAsync(module.TrackId, module.Order, ct);
        if (next is null)
            return false;


        // 5) Unlock, idempotent
        var nextProgress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(userId, next.Id, ct);

        if (nextProgress is null)
        {
            await unitOfWork.UserProgresses.AddAsync(new UserProgress
            {
                UserId = userId,
                ModuleId = next.Id,
                TrackId = next.TrackId,
                IsUnlocked = true
            }, ct);
            return true;
        }

        if (nextProgress.IsUnlocked)
            return false;

        nextProgress.IsUnlocked = true;
        return true;



    }
}
