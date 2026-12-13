using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IProblemVerifier
{
    Task<VerificationOutcome> VerifyAsync(
        Guid userId, Guid moduleProblemId, string repositoryName, CancellationToken ct = default);
}
