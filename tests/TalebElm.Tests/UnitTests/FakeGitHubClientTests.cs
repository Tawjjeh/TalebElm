using TalebElm.Application.DTOs.External;
using TalebElm.Domain.Exceptions;
using TalebElm.Tests.Fakes;

namespace TalebElm.Tests.UnitTests;

public class FakeGitHubClientTests
{
    [Fact]
    public async Task GetRepositoryWorkflowAndTree_ReturnCannedValuesIncludingTruncatedAndNullDefaults()
    {
        var repo = new GitHubRepository(
            Id: 101,
            Name: "my-kv-store",
            FullName: "octocat/my-kv-store",
            Owner: new GitHubUser(583231L, "octocat"),
            Fork: false,
            DefaultBranch: "main");

        var run = new GitHubWorkflowRun(
            Id: 9001,
            Name: "Tests",
            HeadSha: new string('a', 40),
            Status: "completed",
            Conclusion: "success",
            WorkflowId: 77);

        var truncatedTree = new GitHubGitTree(
            Sha: new string('b', 40),
            Url: "https://api.github.com/repos/octocat/my-kv-store/git/trees/b",
            Tree:
            [
                new GitHubTreeItem(".github/workflows/test.yml", "100644", "blob", new string('c', 40), 512)
            ],
            Truncated: true);

        var nonRecursiveTree = new GitHubGitTree(
            Sha: new string('b', 40),
            Url: "https://api.github.com/repos/octocat/my-kv-store/git/trees/b",
            Tree:
            [
                new GitHubTreeItem("tests", "040000", "tree", new string('d', 40))
            ],
            Truncated: false);

        var fake = new FakeGitHubClient()
            .WithRepository("octocat", "my-kv-store", repo)
            .WithLatestWorkflowRun("octocat", "my-kv-store", "test.yml", "main", run)
            .WithGitTree("octocat", "my-kv-store", run.HeadSha, truncatedTree, recursive: true)
            .WithGitTree("octocat", "my-kv-store", run.HeadSha, nonRecursiveTree, recursive: false);

        var fetchedRepo = await fake.GetRepositoryAsync("OCTOCAT", "my-kv-store");
        var missingRepo = await fake.GetRepositoryAsync("octocat", "does-not-exist");
        var fetchedRun = await fake.GetLatestWorkflowRunAsync("octocat", "my-kv-store", "test.yml", "main");
        var missingRun = await fake.GetLatestWorkflowRunAsync("octocat", "my-kv-store", "other.yml", "main");
        var fetchedRecursiveTree = await fake.GetGitTreeAsync("octocat", "my-kv-store", run.HeadSha, recursive: true);
        var fetchedShallowTree = await fake.GetGitTreeAsync("octocat", "my-kv-store", run.HeadSha, recursive: false);
        var missingTree = await fake.GetGitTreeAsync("octocat", "my-kv-store", new string('f', 40));

        Assert.Equal(repo, fetchedRepo);
        Assert.Null(missingRepo);
        Assert.Equal(run, fetchedRun);
        Assert.Null(missingRun);
        Assert.NotNull(fetchedRecursiveTree);
        Assert.True(fetchedRecursiveTree.Truncated);
        Assert.NotNull(fetchedShallowTree);
        Assert.False(fetchedShallowTree.Truncated);
        Assert.Null(missingTree);

        Assert.Equal(2, fake.RepositoryCalls.Count);
        Assert.Equal(2, fake.WorkflowRunCalls.Count);
        Assert.Equal(3, fake.GitTreeCalls.Count);
    }

    [Fact]
    public async Task OutageSimulation_ThrowsExternalServiceUnavailablePerOperationAndGlobally()
    {
        var fake = new FakeGitHubClient().SimulateOutage("GitHub rate limited");

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetRepositoryAsync("o", "r"));
        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetLatestWorkflowRunAsync("o", "r", "test.yml", "main"));
        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetGitTreeAsync("o", "r", new string('a', 40)));

        fake.ClearOutage().SimulateGitTreeOutage();

        Assert.Null(await fake.GetRepositoryAsync("o", "r"));
        Assert.Null(await fake.GetLatestWorkflowRunAsync("o", "r", "test.yml", "main"));
        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetGitTreeAsync("o", "r", new string('a', 40)));
    }

    [Fact]
    public async Task Operations_HonorCancellationToken()
    {
        var fake = new FakeGitHubClient();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.GetRepositoryAsync("o", "r", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.GetLatestWorkflowRunAsync("o", "r", "test.yml", "main", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.GetGitTreeAsync("o", "r", new string('a', 40), true, cts.Token));

        Assert.Empty(fake.RepositoryCalls);
        Assert.Empty(fake.WorkflowRunCalls);
        Assert.Empty(fake.GitTreeCalls);
    }
}
