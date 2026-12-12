using System.Globalization;
using System.Text.RegularExpressions;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed partial class GitHubTaskVerifier(
    IUnitOfWork unitOfWork,
    IGitHubClient gitHubClient) : IGitHubTaskVerifier
{
    [GeneratedRegex("^[0-9a-fA-F]{40}$")]
    private static partial Regex GitShaRegex();

    public async Task<VerificationOutcome> VerifyProvenanceAndWorkflowAsync(
        Guid userId,
        Guid gitHubTaskId,
        string repositoryName,
        CancellationToken ct = default)
    {
        if (!TryParseRepositoryFullName(repositoryName, out var owner, out var repo))
            return Fail(VerificationFailureReason.InvalidRepository);

        var task = await unitOfWork.GitHubTasks.GetByIdAsync(gitHubTaskId, ct);
        if (task is null)
            return Fail(VerificationFailureReason.ProblemNotFound);

        var account = await unitOfWork.UserExternalAccounts
            .GetByUserAndPlatformAsync(userId, ExternalPlatform.GitHub, ct);
        if (account is not { Status: AccountVerificationStatus.Verified }
            || string.IsNullOrWhiteSpace(account.ExternalNumericId))
        {
            return Fail(VerificationFailureReason.RepositoryNotOwnedByUser);
        }

        // External API calls occur with zero DB writes; ExternalServiceUnavailableException propagates to 503.
        var repoInfo = await gitHubClient.GetRepositoryAsync(owner, repo, ct);
        if (repoInfo is null || repoInfo.Private)
            return Fail(VerificationFailureReason.InvalidRepository);

        var repoOwnerNumericId = repoInfo.Owner.Id.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(repoOwnerNumericId, account.ExternalNumericId, StringComparison.Ordinal))
            return Fail(VerificationFailureReason.RepositoryNotOwnedByUser);

        if (repoInfo.TemplateRepository is null
            || !string.Equals(repoInfo.TemplateRepository.FullName, task.TemplateRepository, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(VerificationFailureReason.TemplateProvenanceMismatch);
        }

        if (string.IsNullOrWhiteSpace(repoInfo.DefaultBranch))
            return Fail(VerificationFailureReason.InvalidRepository);

        var latestRun = await gitHubClient.GetLatestWorkflowRunAsync(
            owner,
            repo,
            task.WorkflowFileName,
            repoInfo.DefaultBranch,
            ct);

        if (latestRun is null
            || !string.Equals(latestRun.Status, "completed", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(latestRun.Conclusion, "success", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(latestRun.HeadSha)
            || !GitShaRegex().IsMatch(latestRun.HeadSha))
        {
            return Fail(VerificationFailureReason.WorkflowNotSucceeded);
        }

        return new VerificationOutcome(
            Success: true,
            Reason: VerificationFailureReason.None,
            TaskVersionId: null,
            VerifiedHeadCommitSha: latestRun.HeadSha.ToLowerInvariant());
    }

    private static bool TryParseRepositoryFullName(string? repositoryName, out string owner, out string repo)
    {
        owner = string.Empty;
        repo = string.Empty;

        if (string.IsNullOrWhiteSpace(repositoryName))
            return false;

        var trimmed = repositoryName.Trim();
        var parts = trimmed.Split('/');
        if (parts.Length != 2)
            return false;

        if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            return false;

        if (parts[0].Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || parts[1].Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        owner = parts[0];
        repo = parts[1];
        return true;
    }

    private static VerificationOutcome Fail(VerificationFailureReason reason)
        => new(false, reason, null, null);
}
