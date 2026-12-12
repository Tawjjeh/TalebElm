using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Verifies GitHub repository ownership, template provenance, and latest CI workflow run
/// success for a learner submission without mutating persistence state (Decisions 24, 31, 33, 35).
/// </summary>
public interface IGitHubTaskVerifier
{
    Task<VerificationOutcome> VerifyProvenanceAndWorkflowAsync(
        Guid userId,
        Guid gitHubTaskId,
        string repositoryName,
        CancellationToken ct = default);
}
