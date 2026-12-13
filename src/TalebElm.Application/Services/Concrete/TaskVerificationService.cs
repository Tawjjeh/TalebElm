using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class TaskVerificationService(IUnitOfWork unitOfWork,
                                            IGitHubClient github) : ITaskVerificationService
{
    public async Task<VerificationOutcome> VerifyRepositoryAsync(Guid userId, Guid gitHubTaskId, string repositoryName,
        string? requiredJobName = null, CancellationToken ct = default)
    {
        //. inclduing only two parts before and after '/'
        var parts = repositoryName.Split('/');
        if (parts.Length != 2)
            return Failure(VerificationFailureReason.InvalidRepository);

        var linked = await unitOfWork.UserExternalAccounts.GetByUserAndPlatformAsync(userId, ExternalPlatform.GitHub, ct);
        if (linked?.VerifiedAtUtc is null || linked.ExternalNumericId is null)
            return Failure(VerificationFailureReason.RepositoryNotOwnedByUser);

        var task = await unitOfWork.GitHubTasks.GetByIdAsync(gitHubTaskId, ct);
        if (task is null)
            return Failure(VerificationFailureReason.ProblemNotFound);

        var repository = await github.GetRepositoryAsync(parts[0], parts[1], ct);
        if (repository is null)
            return Failure(VerificationFailureReason.InvalidRepository);

        if (!string.Equals(repository.Owner.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                           ,linked.ExternalNumericId, StringComparison.Ordinal))
            return Failure(VerificationFailureReason.RepositoryNotOwnedByUser);

        if (string.IsNullOrWhiteSpace(repository.DefaultBranch))
            return Failure(VerificationFailureReason.InvalidRepository);

        var run = await github.GetLatestWorkflowRunAsync(parts[0], parts[1], task.WorkflowFileName, repository.DefaultBranch, ct);
        if (run is null)
            return Failure(VerificationFailureReason.JobNotFound);

        if (!string.Equals(run.Status, "completed", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(run.Conclusion, "success", StringComparison.OrdinalIgnoreCase))
            return Failure(VerificationFailureReason.WorkflowNotSucceeded);

        var tree = await github.GetGitTreeAsync(parts[0], parts[1], run.HeadSha, recursive: true, cancellationToken: ct);
        if (tree is null || tree.Truncated)
            throw new ExternalServiceUnavailableException("GitHub returned an incomplete repository tree.");

        var workflowPath = $".github/workflows/{task.WorkflowFileName}";
        var workflow = tree.Tree.FirstOrDefault(item => item.Path == workflowPath && item.Type == "blob");

        var tests = tree.Tree.FirstOrDefault(item => item.Path == "tests" && item.Type == "tree");
        if (workflow is null || tests is null)
            return Failure(VerificationFailureReason.TemplateProvenanceMismatch);

        var versions = await unitOfWork.TaskVersions.GetByTaskIdAsync(gitHubTaskId, ct);

        var matches = versions.Where(version =>
            string.Equals(version.WorkflowFileSha, workflow.Sha, StringComparison.OrdinalIgnoreCase)
            && string.Equals(version.TestTreeSha, tests.Sha, StringComparison.OrdinalIgnoreCase)).ToList();

        var accepted = matches.FirstOrDefault(version => version.Status is TaskVersionStatus.Active or TaskVersionStatus.Deprecated);
        if (accepted is not null)
            return new VerificationOutcome(true, VerificationFailureReason.None, accepted.Id, run.HeadSha);

        return matches.Any(version => version.Status == TaskVersionStatus.Retired)
            ? Failure(VerificationFailureReason.TaskVersionRetired)
            : Failure(VerificationFailureReason.TemplateProvenanceMismatch);
    }

    private static VerificationOutcome Failure(VerificationFailureReason reason) => new(false, reason, null, null);
}
