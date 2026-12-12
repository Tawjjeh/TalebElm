using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class TaskVersionRepositoryTests : SqliteTestBase
{
    private readonly GitHubTaskRepository _taskRepository;
    private readonly TaskVersionRepository _versionRepository;

    public TaskVersionRepositoryTests()
    {
        _taskRepository = new GitHubTaskRepository(DbContext);
        _versionRepository = new TaskVersionRepository(DbContext);
    }

    [Fact]
    public async Task GetByTaskIdAsync_ReturnsOnlyTargetTasksVersionsInDeterministicOrder()
    {
        var taskA = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-a" };
        var taskB = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-b" };
        await _taskRepository.AddAsync(taskA);
        await _taskRepository.AddAsync(taskB);
        await SaveChangesAsync();

        var v1 = NewVersion(taskA.Id, "v1.0.0", TaskVersionStatus.Deprecated);
        var v2 = NewVersion(taskA.Id, "v2.0.0", TaskVersionStatus.Active);
        var other = NewVersion(taskB.Id, "v1.0.0", TaskVersionStatus.Active);

        await _versionRepository.AddAsync(v1);
        await _versionRepository.AddAsync(v2);
        await _versionRepository.AddAsync(other);
        await SaveChangesAsync();
        ClearTracker();

        var versions = await _versionRepository.GetByTaskIdAsync(taskA.Id);

        Assert.Equal(2, versions.Count);
        Assert.All(versions, v => Assert.Equal(taskA.Id, v.GitHubTaskId));
        Assert.Contains(versions, v => v.VersionTag == "v1.0.0");
        Assert.Contains(versions, v => v.VersionTag == "v2.0.0");
    }

    [Fact]
    public async Task GetByIdForTaskAsync_ReturnsNullWhenVersionBelongsToDifferentTask()
    {
        var taskA = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-a" };
        var taskB = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-b" };
        await _taskRepository.AddAsync(taskA);
        await _taskRepository.AddAsync(taskB);
        await SaveChangesAsync();

        var version = NewVersion(taskA.Id, "v1.0.0", TaskVersionStatus.Active);
        await _versionRepository.AddAsync(version);
        await SaveChangesAsync();
        ClearTracker();

        Assert.NotNull(await _versionRepository.GetByIdForTaskAsync(taskA.Id, version.Id));
        Assert.Null(await _versionRepository.GetByIdForTaskAsync(taskB.Id, version.Id));
    }

    [Fact]
    public async Task ExistsActiveForTaskAsync_RespectsExcludeVersionId()
    {
        var task = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-a" };
        await _taskRepository.AddAsync(task);
        await SaveChangesAsync();

        var active = NewVersion(task.Id, "v1.0.0", TaskVersionStatus.Active);
        await _versionRepository.AddAsync(active);
        await SaveChangesAsync();
        ClearTracker();

        Assert.True(await _versionRepository.ExistsActiveForTaskAsync(task.Id));
        Assert.False(await _versionRepository.ExistsActiveForTaskAsync(task.Id, excludeVersionId: active.Id));
        Assert.True(await _versionRepository.ExistsActiveForTaskAsync(task.Id, excludeVersionId: Guid.NewGuid()));
    }

    [Fact]
    public async Task ExistsVersionTagAsync_RespectsExcludeVersionId()
    {
        var task = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "Tawjjeh/task-a" };
        await _taskRepository.AddAsync(task);
        await SaveChangesAsync();

        var version = NewVersion(task.Id, "v1.0.0", TaskVersionStatus.Active);
        await _versionRepository.AddAsync(version);
        await SaveChangesAsync();
        ClearTracker();

        Assert.True(await _versionRepository.ExistsVersionTagAsync(task.Id, "v1.0.0"));
        Assert.False(await _versionRepository.ExistsVersionTagAsync(task.Id, "v1.0.0", excludeVersionId: version.Id));
        Assert.False(await _versionRepository.ExistsVersionTagAsync(task.Id, "v2.0.0"));
    }

    private static TaskVersion NewVersion(Guid taskId, string tag, TaskVersionStatus status)
        => new()
        {
            Id = Guid.NewGuid(),
            GitHubTaskId = taskId,
            VersionTag = tag,
            CommitSha = new string('a', 40),
            WorkflowFileSha = new string('b', 40),
            TestTreeSha = new string('c', 40),
            Status = status
        };
}
