using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Services.Concrete;

public sealed class GitHubIntegrityChecker(IGitHubClient gitHubClient) : IGitHubIntegrityChecker
{
    private static readonly HashSet<string> ForbiddenRootBuildFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "global.json",
        "Directory.Build.props",
        "Directory.Build.targets",
        "Directory.Packages.props",
        "NuGet.config"
    };

    public async Task<VerificationOutcome> VerifyTreeIntegrityAsync(
        string owner,
        string repo,
        string headCommitSha,
        GitHubTask task,
        IReadOnlyList<TaskVersion> versions,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(versions);

        if (string.IsNullOrWhiteSpace(owner)
            || string.IsNullOrWhiteSpace(repo)
            || string.IsNullOrWhiteSpace(headCommitSha)
            || string.IsNullOrWhiteSpace(task.WorkflowFileName))
        {
            return FailIntegrity();
        }

        var tree = await gitHubClient.GetGitTreeAsync(owner, repo, headCommitSha, recursive: true, ct);

        // Fail closed on missing or truncated trees (Decision 35).
        if (tree is null || tree.Truncated || tree.Tree is null)
            return FailIntegrity();

        // Reject root-level build overrides that could alter test execution outside tests/ (Decision 35).
        if (ContainsForbiddenRootBuildOverride(tree.Tree))
            return FailIntegrity();

        var workflowFileName = task.WorkflowFileName.Trim().TrimStart('/');
        var workflowPath = workflowFileName.StartsWith(".github/workflows/", StringComparison.Ordinal)
            ? workflowFileName
            : $".github/workflows/{workflowFileName}";

        var workflowEntry = tree.Tree.FirstOrDefault(item =>
            string.Equals(item.Type, "blob", StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Path, workflowPath, StringComparison.Ordinal));

        var testsTreeEntry = tree.Tree.FirstOrDefault(item =>
            string.Equals(item.Type, "tree", StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Path, "tests", StringComparison.Ordinal));

        if (workflowEntry is null || testsTreeEntry is null)
            return FailIntegrity();

        var matchingVersions = versions
            .Where(v =>
                string.Equals(v.WorkflowFileSha, workflowEntry.Sha, StringComparison.OrdinalIgnoreCase)
                && string.Equals(v.TestTreeSha, testsTreeEntry.Sha, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matchingVersions.Count == 0)
            return FailIntegrity();

        var allowedVersion = matchingVersions.FirstOrDefault(v => v.Status == TaskVersionStatus.Active)
            ?? matchingVersions.FirstOrDefault(v => v.Status == TaskVersionStatus.Deprecated);

        if (allowedVersion is not null)
        {
            return new VerificationOutcome(
                Success: true,
                Reason: VerificationFailureReason.None,
                TaskVersionId: allowedVersion.Id,
                VerifiedHeadCommitSha: headCommitSha);
        }

        var retiredVersion = matchingVersions.FirstOrDefault(v => v.Status == TaskVersionStatus.Retired);
        if (retiredVersion is not null)
        {
            return new VerificationOutcome(
                Success: false,
                Reason: VerificationFailureReason.TaskVersionRetired,
                TaskVersionId: retiredVersion.Id,
                VerifiedHeadCommitSha: null);
        }

        return FailIntegrity();
    }

    private static bool ContainsForbiddenRootBuildOverride(
        IReadOnlyList<Application.DTOs.External.GitHubTreeItem> entries)
    {
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Path))
                continue;

            // Only root-level files can silently override builds across the whole repo without modifying tests/.
            if (entry.Path.Contains('/'))
                continue;

            if (ForbiddenRootBuildFiles.Contains(entry.Path)
                || entry.Path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                || entry.Path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static VerificationOutcome FailIntegrity()
        => new(false, VerificationFailureReason.IntegrityCheckFailed, null, null);
}
