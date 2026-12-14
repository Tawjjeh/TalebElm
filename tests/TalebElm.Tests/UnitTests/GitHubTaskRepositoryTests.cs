using TalebElm.Domain.Entities;
using TalebElm.Infrastructure.Persistence.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class GitHubTaskRepositoryTests : SqliteTestBase
{
    private readonly GitHubTaskRepository _repository;

    public GitHubTaskRepositoryTests() => _repository = new GitHubTaskRepository(DbContext);

    private static GitHubTask NewTask(string template = "org/template")
        => new() { Id = Guid.NewGuid(), TemplateRepository = template };

    [Fact]
    public async Task GetByIdAsync_WhenTaskExists_ReturnsIt()
    {
        var task = NewTask();
        await _repository.AddAsync(task);
        await SaveChangesAsync();
        ClearTracker();

        var found = await _repository.GetByIdAsync(task.Id);

        Assert.NotNull(found);
        Assert.Equal("org/template", found.TemplateRepository);
        Assert.Equal("test.yml", found.WorkflowFileName);
    }

    [Fact]
    public async Task GetByIdAsync_WhenTaskDoesNotExist_ReturnsNull()
    {
        var found = await _repository.GetByIdAsync(Guid.NewGuid());

        Assert.Null(found);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsInactiveTasksToo()
    {
        var task = NewTask();
        task.IsActive = false;
        await _repository.AddAsync(task);
        await SaveChangesAsync();
        ClearTracker();

        var found = await _repository.GetByIdAsync(task.Id);

        Assert.NotNull(found);
        Assert.False(found.IsActive);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsEveryTask()
    {
        await _repository.AddAsync(NewTask("org/a"));
        await _repository.AddAsync(NewTask("org/b"));
        await SaveChangesAsync();
        ClearTracker();

        var all = await _repository.GetAllAsync();

        Assert.Equal(2, all.Count);
    }
}
