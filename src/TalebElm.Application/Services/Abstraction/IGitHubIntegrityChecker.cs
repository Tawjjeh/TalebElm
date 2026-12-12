using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;

namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Verifies cryptographic Git blob/tree SHA integrity for a learner repository commit
/// against the official <see cref="TaskVersion"/> definitions of a <see cref="GitHubTask"/>
/// (Decision 35).
/// </summary>
public interface IGitHubIntegrityChecker
{
    Task<VerificationOutcome> VerifyTreeIntegrityAsync(
        string owner,
        string repo,
        string headCommitSha,
        GitHubTask task,
        IReadOnlyList<TaskVersion> versions,
        CancellationToken ct = default);
}
