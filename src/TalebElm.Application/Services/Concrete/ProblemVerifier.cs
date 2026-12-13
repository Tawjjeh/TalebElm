using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class ProblemVerifier(IUnitOfWork unitOfWork, ITaskVerificationService taskVerificationService) : IProblemVerifier
{
    public async Task<VerificationOutcome> VerifyAsync(Guid userId, Guid moduleProblemId, string repositoryName, CancellationToken ct = default)
    {
        var problem = await unitOfWork.ModuleProblems.GetByIdAsync(moduleProblemId, ct)
            ?? throw new NotFoundException($"Module problem '{moduleProblemId}' was not found.");

        if (problem.Kind != ProblemKind.GitHubTask || problem.GitHubTaskId is null)
            throw new ValidationException("Only GitHub task problems can be verified with a repository.");

        return await taskVerificationService.VerifyRepositoryAsync(
            userId, problem.GitHubTaskId.Value, repositoryName, ct: ct);
    }
}
