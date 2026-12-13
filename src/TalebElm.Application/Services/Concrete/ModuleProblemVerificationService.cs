using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class ModuleProblemVerificationService(
    IUnitOfWork unitOfWork,
    IProblemVerifier problemVerifier,
    IProgressionService progressionService,
    IValidator<ModuleProblemRequestDTO> requestValidator) : IModuleProblemVerificationService
{
    public async Task<VerificationOutcome> VerifyAsync(Guid userId, Guid moduleProblemId, string repositoryName, CancellationToken ct = default)
    {
        var problem = await unitOfWork.ModuleProblems.GetByIdAsync(moduleProblemId, ct)
            ?? throw new NotFoundException($"Module problem '{moduleProblemId}' was not found.");
        var progress = await unitOfWork.UserProgresses.GetByUserAndModuleAsync(userId, problem.ModuleId, ct);
        if (progress is null || !progress.IsUnlocked)
            throw new ForbiddenException($"Module '{problem.ModuleId}' is locked for learner '{userId}'.");
        await requestValidator.ValidateAndThrowAsync(new ModuleProblemRequestDTO { repositoryName = repositoryName }, ct);

        var outcome = await problemVerifier.VerifyAsync(userId, moduleProblemId, repositoryName, ct);
        if (!outcome.Success)
            return outcome;
        if (outcome.TaskVersionId is null || string.IsNullOrWhiteSpace(outcome.VerifiedHeadCommitSha))
            return new VerificationOutcome(false, VerificationFailureReason.TemplateProvenanceMismatch, null, null);

        await unitOfWork.ExecuteInTransactionAsync(async transactionToken =>
        {
            var existing = await unitOfWork.UserProblemCompletions.GetByUserAndProblemAsync(userId, moduleProblemId, transactionToken);
            if (existing is null)
            {
                await unitOfWork.UserProblemCompletions.AddAsync(new UserProblemCompletion(userId, problem, DateTime.UtcNow,
                    verifiedHeadCommitSha: outcome.VerifiedHeadCommitSha, taskVersionId: outcome.TaskVersionId), transactionToken);
                await unitOfWork.SaveChangesAsync(transactionToken);
            }
            await progressionService.TryUnlockNextModuleAsync(userId, problem.ModuleId, transactionToken);
            await unitOfWork.SaveChangesAsync(transactionToken);
        }, ct);
        return outcome;
    }
}
