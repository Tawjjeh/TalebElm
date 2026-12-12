using Moq;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class GitHubTaskVerifierTests
{
    private const string ValidHeadSha = "0123456789abcdef0123456789abcdef01234567";
    private const long LinkedGitHubUserId = 583231L;

    private static GitHubTask CreateTask() => new()
    {
        Id = Guid.NewGuid(),
        TemplateRepository = "Tawjjeh/task-kv-store-template",
        WorkflowFileName = "test.yml"
    };

    private static UserExternalAccount CreateVerifiedAccount(Guid userId) => new()
    {
        UserId = userId,
        Platform = ExternalPlatform.GitHub,
        Handle = "octocat",
        ExternalNumericId = LinkedGitHubUserId.ToString(),
        Status = AccountVerificationStatus.Verified,
        VerifiedAtUtc = DateTime.UtcNow
    };

    private static GitHubRepository CreateValidRepo(
        long ownerId = LinkedGitHubUserId,
        bool isPrivate = false,
        string? templateFullName = "Tawjjeh/task-kv-store-template",
        string? defaultBranch = "main")
        => new(
            Id: 1001,
            Name: "my-kv-store",
            FullName: "octocat/my-kv-store",
            Owner: new GitHubUser(ownerId, "octocat"),
            Fork: false,
            DefaultBranch: defaultBranch,
            Private: isPrivate,
            TemplateRepository: templateFullName is null
                ? null
                : new GitHubTemplateRepository(900, "task-kv-store-template", templateFullName));

    private static GitHubWorkflowRun CreateRun(
        string status = "completed",
        string? conclusion = "success",
        string headSha = ValidHeadSha)
        => new(100, "CI", headSha, status, conclusion, 42);

    private static (GitHubTaskVerifier Verifier, Mock<IUnitOfWork> UnitOfWork, Mock<IGitHubClient> GitHubClient) CreateVerifier(
        Guid userId,
        GitHubTask? task,
        UserExternalAccount? account,
        GitHubRepository? repo = null,
        GitHubWorkflowRun? run = null)
    {
        var taskRepo = new Mock<IGitHubTaskRepository>();
        if (task is not null)
            taskRepo.Setup(r => r.GetByIdAsync(task.Id, It.IsAny<CancellationToken>())).ReturnsAsync(task);

        var accountRepo = new Mock<IUserExternalAccountRepository>();
        accountRepo.Setup(r => r.GetByUserAndPlatformAsync(userId, ExternalPlatform.GitHub, It.IsAny<CancellationToken>()))
            .ReturnsAsync(account);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GitHubTasks).Returns(taskRepo.Object);
        uow.Setup(u => u.UserExternalAccounts).Returns(accountRepo.Object);

        var gh = new Mock<IGitHubClient>();
        gh.Setup(c => c.GetRepositoryAsync("octocat", "my-kv-store", It.IsAny<CancellationToken>()))
            .ReturnsAsync(repo);
        gh.Setup(c => c.GetLatestWorkflowRunAsync("octocat", "my-kv-store", "test.yml", "main", It.IsAny<CancellationToken>()))
            .ReturnsAsync(run);

        return (new GitHubTaskVerifier(uow.Object, gh.Object), uow, gh);
    }

    [Fact]
    public async Task VerifyProvenanceAndWorkflowAsync_ValidRepoAndSuccessfulRun_ReturnsSuccessWithoutDbWrite()
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, uow, _) = CreateVerifier(userId, task, CreateVerifiedAccount(userId), CreateValidRepo(), CreateRun());

        var outcome = await verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");

        Assert.True(outcome.Success);
        Assert.Equal(VerificationFailureReason.None, outcome.Reason);
        Assert.Equal(ValidHeadSha, outcome.VerifiedHeadCommitSha);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("just-a-repo-name")]
    [InlineData("a/b/c")]
    [InlineData("owner/")]
    [InlineData("/repo")]
    [InlineData("bad owner/repo")]
    public async Task VerifyProvenanceAndWorkflowAsync_MalformedRepoName_ReturnsInvalidRepository(string badRepo)
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, _, gh) = CreateVerifier(userId, task, CreateVerifiedAccount(userId));

        var outcome = await verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, badRepo);

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.InvalidRepository, outcome.Reason);
        gh.Verify(c => c.GetRepositoryAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyProvenanceAndWorkflowAsync_UnlinkedOrPendingGitHubAccount_ReturnsRepositoryNotOwnedByUser()
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();

        var (unlinkedVerifier, _, _) = CreateVerifier(userId, task, null);
        var unlinked = await unlinkedVerifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");
        Assert.False(unlinked.Success);
        Assert.Equal(VerificationFailureReason.RepositoryNotOwnedByUser, unlinked.Reason);

        var pendingAccount = CreateVerifiedAccount(userId);
        pendingAccount.Status = AccountVerificationStatus.Pending;
        var (pendingVerifier, _, _) = CreateVerifier(userId, task, pendingAccount);
        var pending = await pendingVerifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");
        Assert.False(pending.Success);
        Assert.Equal(VerificationFailureReason.RepositoryNotOwnedByUser, pending.Reason);
    }

    [Fact]
    public async Task VerifyProvenanceAndWorkflowAsync_MissingOrPrivateRepo_ReturnsInvalidRepository()
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();

        var (missingVerifier, _, _) = CreateVerifier(userId, task, CreateVerifiedAccount(userId), repo: null);
        var missing = await missingVerifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");
        Assert.Equal(VerificationFailureReason.InvalidRepository, missing.Reason);

        var (privateVerifier, _, _) = CreateVerifier(userId, task, CreateVerifiedAccount(userId), repo: CreateValidRepo(isPrivate: true));
        var priv = await privateVerifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");
        Assert.Equal(VerificationFailureReason.InvalidRepository, priv.Reason);
    }

    [Fact]
    public async Task VerifyProvenanceAndWorkflowAsync_OwnerNumericIdMismatch_ReturnsRepositoryNotOwnedByUser()
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, _, _) = CreateVerifier(userId, task, CreateVerifiedAccount(userId), CreateValidRepo(ownerId: 999999L));

        var outcome = await verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.RepositoryNotOwnedByUser, outcome.Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OtherOrg/other-template")]
    public async Task VerifyProvenanceAndWorkflowAsync_TemplateProvenanceMismatch_ReturnsTemplateProvenanceMismatch(string? template)
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, _, _) = CreateVerifier(userId, task, CreateVerifiedAccount(userId), CreateValidRepo(templateFullName: template));

        var outcome = await verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.TemplateProvenanceMismatch, outcome.Reason);
    }

    [Theory]
    [InlineData("in_progress", null, ValidHeadSha)]
    [InlineData("queued", null, ValidHeadSha)]
    [InlineData("completed", "failure", ValidHeadSha)]
    [InlineData("completed", "cancelled", ValidHeadSha)]
    [InlineData("completed", "success", "not-a-valid-sha")]
    public async Task VerifyProvenanceAndWorkflowAsync_UnsuccessfulWorkflowRun_ReturnsWorkflowNotSucceeded(
        string status,
        string? conclusion,
        string headSha)
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, _, _) = CreateVerifier(
            userId, task, CreateVerifiedAccount(userId), CreateValidRepo(), CreateRun(status, conclusion, headSha));

        var outcome = await verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store");

        Assert.False(outcome.Success);
        Assert.Equal(VerificationFailureReason.WorkflowNotSucceeded, outcome.Reason);
    }

    [Fact]
    public async Task VerifyProvenanceAndWorkflowAsync_GitHubOutage_PropagatesExternalServiceUnavailableWithoutWrites()
    {
        var userId = Guid.NewGuid();
        var task = CreateTask();
        var (verifier, uow, gh) = CreateVerifier(userId, task, CreateVerifiedAccount(userId));
        gh.Setup(c => c.GetRepositoryAsync("octocat", "my-kv-store", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceUnavailableException("GitHub down"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            verifier.VerifyProvenanceAndWorkflowAsync(userId, task.Id, "octocat/my-kv-store"));

        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
