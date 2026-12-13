using Moq;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;

namespace TalebElm.Tests.UnitTests;

public class GitHubIntegrityCheckerTests
{
    private const string HeadCommitSha = "1111111111111111111111111111111111111111";
    private const string WorkflowBlobSha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string TestsTreeSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string TamperedSha = "cccccccccccccccccccccccccccccccccccccccc";

    private static GitHubTask CreateTask(string workflowFileName = "test.yml")
        => new()
        {
            Id = Guid.NewGuid(),
            TemplateRepository = "Tawjjeh/task-kv-store-template",
            WorkflowFileName = workflowFileName
        };

    private static TaskVersion CreateVersion(
        Guid taskId,
        TaskVersionStatus status,
        string workflowSha = WorkflowBlobSha,
        string testsSha = TestsTreeSha)
        => new()
        {
            Id = Guid.NewGuid(),
            GitHubTaskId = taskId,
            VersionTag = $"v1-{status}",
            CommitSha = HeadCommitSha,
            WorkflowFileSha = workflowSha,
            TestTreeSha = testsSha,
            Status = status
        };

    private static GitHubGitTree CreateValidTree(
        string workflowPath = ".github/workflows/test.yml",
        string workflowSha = WorkflowBlobSha,
        string testsSha = TestsTreeSha,
        bool truncated = false,
        params GitHubTreeItem[] extraEntries)
    {
        var items = new List<GitHubTreeItem>
        {
            new(".github", "040000", "tree", "0000000000000000000000000000000000000001"),
            new(".github/workflows", "040000", "tree", "0000000000000000000000000000000000000002"),
            new(workflowPath, "100644", "blob", workflowSha, 512),
            new("src", "040000", "tree", "0000000000000000000000000000000000000003"),
            new("src/App.cs", "100644", "blob", "0000000000000000000000000000000000000004", 120),
            new("tests", "040000", "tree", testsSha),
            new("README.md", "100644", "blob", "0000000000000000000000000000000000000005", 200)
        };
        items.AddRange(extraEntries);

        return new GitHubGitTree(
            Sha: HeadCommitSha,
            Url: "https://api.github.com/repos/octocat/repo/git/trees/" + HeadCommitSha,
            Tree: items,
            Truncated: truncated);
    }

    private static Mock<IGitHubClient> ClientReturning(GitHubGitTree? tree)
    {
        var client = new Mock<IGitHubClient>();
        client.Setup(c => c.GetGitTreeAsync("octocat", "my-repo", HeadCommitSha, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tree);
        return client;
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_ActiveVersionMatch_ReturnsSuccessWithVersionIdAndHeadSha()
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);
        var checker = new GitHubIntegrityChecker(ClientReturning(CreateValidTree()).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);

        Assert.True(outcome.Success);
        Assert.Equal(VerificationFailureReason.None, outcome.Reason);
        Assert.Equal(active.Id, outcome.TaskVersionId);
        Assert.Equal(HeadCommitSha, outcome.VerifiedHeadCommitSha);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_DeprecatedVersionMatch_StillPasses()
    {
        var task = CreateTask();
        var deprecated = CreateVersion(task.Id, TaskVersionStatus.Deprecated);
        var checker = new GitHubIntegrityChecker(ClientReturning(CreateValidTree()).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [deprecated]);

        Assert.True(outcome.Success);
        Assert.Equal(VerificationFailureReason.None, outcome.Reason);
        Assert.Equal(deprecated.Id, outcome.TaskVersionId);
        Assert.Equal(HeadCommitSha, outcome.VerifiedHeadCommitSha);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_MissingWorkflowFile_ReturnsIntegrityCheckFailed()
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);
        var tree = CreateValidTree(workflowPath: ".github/workflows/other.yml");
        var checker = new GitHubIntegrityChecker(ClientReturning(tree).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync(
            "octocat", "my-repo", HeadCommitSha, task, [active]);

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, outcome.Reason);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_ActiveAndDeprecatedShareShas_PrefersActiveVersion()
    {
        var task = CreateTask();
        var deprecated = CreateVersion(task.Id, TaskVersionStatus.Deprecated);
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);
        var checker = new GitHubIntegrityChecker(ClientReturning(CreateValidTree()).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [deprecated, active]);

        Assert.True(outcome.Success);
        Assert.Equal(VerificationFailureReason.None, outcome.Reason);
        Assert.Equal(active.Id, outcome.TaskVersionId);
        Assert.Equal(HeadCommitSha, outcome.VerifiedHeadCommitSha);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_RetiredVersionMatch_ReturnsTaskVersionRetired()
    {
        var task = CreateTask();
        var retired = CreateVersion(task.Id, TaskVersionStatus.Retired);
        var checker = new GitHubIntegrityChecker(ClientReturning(CreateValidTree()).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [retired]);

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.TaskVersionRetired, outcome.Reason);
        Assert.Equal(retired.Id, outcome.TaskVersionId);
        Assert.Null(outcome.VerifiedHeadCommitSha);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_TamperedTestsOrWorkflowSha_ReturnsIntegrityCheckFailed()
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);

        var tamperedTestsChecker = new GitHubIntegrityChecker(
            ClientReturning(CreateValidTree(testsSha: TamperedSha)).Object);
        var testsOutcome = await tamperedTestsChecker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);
        Assert.False(testsOutcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, testsOutcome.Reason);

        var tamperedWorkflowChecker = new GitHubIntegrityChecker(
            ClientReturning(CreateValidTree(workflowSha: TamperedSha)).Object);
        var workflowOutcome = await tamperedWorkflowChecker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);
        Assert.False(workflowOutcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, workflowOutcome.Reason);
    }

    [Theory]
    [InlineData("global.json")]
    [InlineData("Directory.Build.props")]
    [InlineData("Directory.Build.targets")]
    [InlineData("Directory.Packages.props")]
    [InlineData("NuGet.config")]
    [InlineData("Override.sln")]
    [InlineData("Override.slnx")]
    public async Task VerifyTreeIntegrityAsync_UnexpectedRootBuildOverrideFile_ReturnsIntegrityCheckFailed(string rootFile)
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);
        var treeWithOverride = CreateValidTree(
            extraEntries: new GitHubTreeItem(rootFile, "100644", "blob", TamperedSha, 42));
        var checker = new GitHubIntegrityChecker(ClientReturning(treeWithOverride).Object);

        var outcome = await checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, outcome.Reason);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_TruncatedOrMissingTree_FailsClosed()
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);

        var truncatedChecker = new GitHubIntegrityChecker(ClientReturning(CreateValidTree(truncated: true)).Object);
        var truncatedOutcome = await truncatedChecker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);
        Assert.False(truncatedOutcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, truncatedOutcome.Reason);

        var missingChecker = new GitHubIntegrityChecker(ClientReturning(null).Object);
        var missingOutcome = await missingChecker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active]);
        Assert.False(missingOutcome.Success);
        Assert.Equal(VerificationFailureReason.IntegrityCheckFailed, missingOutcome.Reason);
    }

    [Fact]
    public async Task VerifyTreeIntegrityAsync_PropagatesOutageAndForwardsCancellationToken()
    {
        var task = CreateTask();
        var active = CreateVersion(task.Id, TaskVersionStatus.Active);
        using var cts = new CancellationTokenSource();

        var client = new Mock<IGitHubClient>();
        client.Setup(c => c.GetGitTreeAsync("octocat", "my-repo", HeadCommitSha, true, cts.Token))
            .ThrowsAsync(new ExternalServiceUnavailableException("GitHub down"));

        var checker = new GitHubIntegrityChecker(client.Object);

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            checker.VerifyTreeIntegrityAsync("octocat", "my-repo", HeadCommitSha, task, [active], cts.Token));

        client.Verify(c => c.GetGitTreeAsync("octocat", "my-repo", HeadCommitSha, true, cts.Token), Times.Once);
    }
}
