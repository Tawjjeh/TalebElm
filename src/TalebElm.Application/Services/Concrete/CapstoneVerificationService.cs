using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class CapstoneVerificationService(IUnitOfWork unitOfWork, ITaskVerificationService taskVerification)
    : ICapstoneVerificationService
{
    public async Task<MilestoneVerificationResponse> VerifyMilestoneAsync(
        Guid userId, Guid milestoneId, string repositoryName, string repositoryUrl,
        CancellationToken ct = default)
    {
        var milestone = await unitOfWork.ProjectMilestones.GetWithProjectAsync(milestoneId, ct)
            ?? throw new NotFoundException($"Milestone {milestoneId} was not found.");

        // 1. Sequential unlocking
        if (milestone.Order > 1)
        {
            var previous = await unitOfWork.ProjectMilestones
                .GetByOrderAsync(milestone.ProjectId, milestone.Order - 1, ct);
            var previousProgress = previous is null
                ? null
                : await unitOfWork.UserMilestoneProgresses.GetByUserIdAndMilestoneIdAsync(userId, previous.Id, ct);

            if (previousProgress is not { IsCompleted: true })
                throw new ForbiddenException("The previous milestone must be completed first.");
        }

        // 2. Module gate (Decision 36a): only IsUnlocked; the final Module never blocks the capstone.
        if (milestone.ModuleId is Guid moduleId)
        {
            var moduleProgress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(userId, moduleId, ct);
            if (moduleProgress is not { IsUnlocked: true })
                throw new ForbiddenException($"Module {moduleId} is not unlocked.");
        }

        // 3. External call first; nothing is written before it returns (Decision 31).
        var outcome = await taskVerification.VerifyRepositoryAsync(userId, milestone.Project.TaskId, repositoryName, milestone.WorkflowJobName, ct);

        if (!outcome.Success)
            return new MilestoneVerificationResponse(milestone.Id, false, outcome.Reason);

        // 4. Idempotent upsert, single save.
        var progress = await unitOfWork.UserMilestoneProgresses.GetByUserIdAndMilestoneIdAsync(userId, milestoneId, ct);
        if (progress is null)
        {
            progress = new UserMilestoneProgress { UserId = userId, MilestoneId = milestoneId };
            await unitOfWork.UserMilestoneProgresses.AddAsync(progress, ct);
        }

        if (!progress.IsCompleted)
            progress.CompletedAtUtc = DateTime.UtcNow;

        progress.IsCompleted = true;
        progress.RepositoryUrl = repositoryUrl;
        progress.HeadCommitSha = outcome.VerifiedHeadCommitSha;

        await unitOfWork.SaveChangesAsync(ct);
        return new MilestoneVerificationResponse(milestone.Id, true, VerificationFailureReason.None);
    }
}
