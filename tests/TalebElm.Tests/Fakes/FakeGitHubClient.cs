using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Exceptions;

namespace TalebElm.Tests.Fakes;

/// <summary>
/// Offline test double for <see cref="IGitHubClient"/> (Decision 30).
/// Supports canned repositories, workflow runs, Git trees (including truncated trees),
/// null not-found defaults, cancellation honoring, call recording, and simulated outages.
/// </summary>
public sealed class FakeGitHubClient : IGitHubClient
{
    private readonly Dictionary<string, GitHubRepository> _repositories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GitHubWorkflowRun> _workflowRuns = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GitHubGitTree> _gitTrees = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<(string Owner, string Repo)> _repositoryCalls = [];
    private readonly List<(string Owner, string Repo, string Workflow, string Branch)> _workflowRunCalls = [];
    private readonly List<(string Owner, string Repo, string TreeSha, bool Recursive)> _gitTreeCalls = [];

    private Exception? _repositoryFailure;
    private Exception? _workflowRunFailure;
    private Exception? _gitTreeFailure;

    public IReadOnlyList<(string Owner, string Repo)> RepositoryCalls => _repositoryCalls;
    public IReadOnlyList<(string Owner, string Repo, string Workflow, string Branch)> WorkflowRunCalls => _workflowRunCalls;
    public IReadOnlyList<(string Owner, string Repo, string TreeSha, bool Recursive)> GitTreeCalls => _gitTreeCalls;

    public FakeGitHubClient WithRepository(string owner, string repo, GitHubRepository repository)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);
        ArgumentNullException.ThrowIfNull(repository);

        _repositories[RepoKey(owner, repo)] = repository;
        return this;
    }

    public FakeGitHubClient WithLatestWorkflowRun(
        string owner,
        string repo,
        string workflow,
        string branch,
        GitHubWorkflowRun run)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);
        ArgumentException.ThrowIfNullOrWhiteSpace(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        ArgumentNullException.ThrowIfNull(run);

        _workflowRuns[WorkflowKey(owner, repo, workflow, branch)] = run;
        return this;
    }

    public FakeGitHubClient WithGitTree(
        string owner,
        string repo,
        string treeSha,
        GitHubGitTree tree,
        bool recursive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);
        ArgumentException.ThrowIfNullOrWhiteSpace(treeSha);
        ArgumentNullException.ThrowIfNull(tree);

        _gitTrees[TreeKey(owner, repo, treeSha, recursive)] = tree;
        return this;
    }

    public FakeGitHubClient SimulateOutage(string message = "Simulated GitHub outage.")
    {
        var failure = new ExternalServiceUnavailableException(message);
        _repositoryFailure = failure;
        _workflowRunFailure = failure;
        _gitTreeFailure = failure;
        return this;
    }

    public FakeGitHubClient SimulateRepositoryOutage(string message = "Simulated GitHub repository outage.")
    {
        _repositoryFailure = new ExternalServiceUnavailableException(message);
        return this;
    }

    public FakeGitHubClient SimulateWorkflowRunOutage(string message = "Simulated GitHub Actions outage.")
    {
        _workflowRunFailure = new ExternalServiceUnavailableException(message);
        return this;
    }

    public FakeGitHubClient SimulateGitTreeOutage(string message = "Simulated GitHub Git tree outage.")
    {
        _gitTreeFailure = new ExternalServiceUnavailableException(message);
        return this;
    }

    public FakeGitHubClient ClearOutage()
    {
        _repositoryFailure = null;
        _workflowRunFailure = null;
        _gitTreeFailure = null;
        return this;
    }

    public Task<GitHubRepository?> GetRepositoryAsync(
        string owner,
        string repo,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _repositoryCalls.Add((owner, repo));

        if (_repositoryFailure is not null)
            return Task.FromException<GitHubRepository?>(_repositoryFailure);

        _repositories.TryGetValue(RepoKey(owner, repo), out var repository);
        return Task.FromResult<GitHubRepository?>(repository);
    }

    public Task<GitHubWorkflowRun?> GetLatestWorkflowRunAsync(
        string owner,
        string repo,
        string workflow,
        string branch,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _workflowRunCalls.Add((owner, repo, workflow, branch));

        if (_workflowRunFailure is not null)
            return Task.FromException<GitHubWorkflowRun?>(_workflowRunFailure);

        _workflowRuns.TryGetValue(WorkflowKey(owner, repo, workflow, branch), out var run);
        return Task.FromResult<GitHubWorkflowRun?>(run);
    }

    public Task<GitHubGitTree?> GetGitTreeAsync(
        string owner,
        string repo,
        string treeSha,
        bool recursive = true,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _gitTreeCalls.Add((owner, repo, treeSha, recursive));

        if (_gitTreeFailure is not null)
            return Task.FromException<GitHubGitTree?>(_gitTreeFailure);

        _gitTrees.TryGetValue(TreeKey(owner, repo, treeSha, recursive), out var tree);
        return Task.FromResult<GitHubGitTree?>(tree);
    }

    private static string RepoKey(string owner, string repo) => $"{owner}/{repo}";

    private static string WorkflowKey(string owner, string repo, string workflow, string branch)
        => $"{owner}/{repo}|{workflow}|{branch}";

    private static string TreeKey(string owner, string repo, string treeSha, bool recursive)
        => $"{owner}/{repo}|{treeSha}|{(recursive ? "1" : "0")}";
}
