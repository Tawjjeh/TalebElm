using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.IntegrationTests;

public class ModuleProblemAdminServiceTests : SqliteTestBase
{
    private readonly ModuleProblemAdminService _sut;

    public ModuleProblemAdminServiceTests()
        => _sut = new ModuleProblemAdminService(new UnitOfWork(DbContext), new ModuleProblemRequestValidator());

    // ---- helpers -------------------------------------------------------

    private async Task<(Module First, Module Second)> CreateModulesAsync()
    {
        var track = new Track { Id = Guid.NewGuid(), Name = "Backend", Description = "Backend track" };
        DbContext.Tracks.Add(track);
        await SaveChangesAsync();

        var first = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Title = "First", Order = 1 };
        var second = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Title = "Second", Order = 2 };
        DbContext.Modules.AddRange(first, second);
        await SaveChangesAsync();
        ClearTracker();

        return (first, second);
    }

    private async Task<ModuleProblem> SeedProblemAsync(Guid moduleId, int order)
    {
        var problem = new ModuleProblem
        {
            Id = Guid.NewGuid(),
            ModuleId = moduleId,
            Title = $"Problem {order}",
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = $"{order}A",
            Order = order
        };

        DbContext.Set<ModuleProblem>().Add(problem);
        await SaveChangesAsync();
        ClearTracker();
        return problem;
    }

    private static ModuleProblemRequest CodeforcesRequest(int order = 1, string title = "Watermelon")
        => new(title, ProblemKind.CodeforcesProblem, "4A", null, order);

    // ---- create --------------------------------------------------------

    [Fact]
    public async Task Create_CodeforcesProblem_PersistsIt()
    {
        var (module, _) = await CreateModulesAsync();

        var response = await _sut.CreateAsync(module.Id, CodeforcesRequest(order: 1));

        ClearTracker();
        var saved = DbContext.Set<ModuleProblem>().Single(p => p.Id == response.Id);
        Assert.Equal(module.Id, saved.ModuleId);
        Assert.Equal("Watermelon", saved.Title);
        Assert.Equal(ProblemKind.CodeforcesProblem, saved.Kind);
        Assert.Equal("4A", saved.ExternalIdentifier);
        Assert.Null(saved.GitHubTaskId);
        Assert.True(saved.IsRequired);
        Assert.Equal(response.Id, saved.Id);
    }

    [Fact]
    public async Task Create_GitHubTaskProblem_PersistsTheTaskId()
    {
        var (module, _) = await CreateModulesAsync();
        var task = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "org/template" };
        DbContext.Set<GitHubTask>().Add(task);
        await SaveChangesAsync();
        ClearTracker();

        var request = new ModuleProblemRequest(
            "Build a REST API", ProblemKind.GitHubTask, "rest-api", task.Id, 1, IsRequired: false);

        var response = await _sut.CreateAsync(module.Id, request);

        Assert.Equal(task.Id, response.GitHubTaskId);
        Assert.False(response.IsRequired);
        ClearTracker();
        Assert.Equal(task.Id, DbContext.Set<ModuleProblem>().Single(p => p.Id == response.Id).GitHubTaskId);
    }

    [Fact]
    public async Task Create_InvalidRequest_ThrowsValidationAndSavesNothing()
    {
        var (module, _) = await CreateModulesAsync();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.CreateAsync(module.Id, CodeforcesRequest(title: "")));

        Assert.Empty(DbContext.Set<ModuleProblem>());
    }

    [Fact]
    public async Task Create_WrongKindRule_ThrowsValidation()
    {
        var (module, _) = await CreateModulesAsync();
        var request = new ModuleProblemRequest("T", ProblemKind.CodeforcesProblem, "4A", Guid.NewGuid(), 1);

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.CreateAsync(module.Id, request));
    }

    [Fact]
    public async Task Create_UnknownModule_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.CreateAsync(Guid.NewGuid(), CodeforcesRequest()));
    }

    [Fact]
    public async Task Create_DuplicateOrderInTheSameModule_ThrowsConflict()
    {
        var (module, _) = await CreateModulesAsync();
        await SeedProblemAsync(module.Id, 1);

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.CreateAsync(module.Id, CodeforcesRequest(order: 1)));
    }

    [Fact]
    public async Task Create_SameOrderInAnotherModule_Succeeds()
    {
        var (module, other) = await CreateModulesAsync();
        await SeedProblemAsync(other.Id, 1);

        var response = await _sut.CreateAsync(module.Id, CodeforcesRequest(order: 1));

        Assert.Equal(module.Id, response.ModuleId);
    }

    // ---- list ----------------------------------------------------------

    [Fact]
    public async Task GetByModule_ReturnsTheModulesProblemsOrderedByOrder()
    {
        var (module, other) = await CreateModulesAsync();
        await SeedProblemAsync(module.Id, 2);
        await SeedProblemAsync(module.Id, 1);
        await SeedProblemAsync(other.Id, 1);

        var result = await _sut.GetByModuleAsync(module.Id);

        Assert.Equal([1, 2], result.Select(p => p.Order));
        Assert.All(result, p => Assert.Equal(module.Id, p.ModuleId));
    }

    [Fact]
    public async Task GetByModule_UnknownModule_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByModuleAsync(Guid.NewGuid()));
    }

    // ---- update --------------------------------------------------------

    [Fact]
    public async Task Update_ChangesTheFields()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);
        var request = new ModuleProblemRequest(
            "Renamed", ProblemKind.CodeforcesProblem, "158B", null, 5, IsRequired: false, Rating: 1200);

        var response = await _sut.UpdateAsync(problem.Id, request);

        Assert.Equal(module.Id, response.ModuleId); // PUT never moves a problem between modules
        ClearTracker();
        var saved = DbContext.Set<ModuleProblem>().Single(p => p.Id == problem.Id);
        Assert.Equal("Renamed", saved.Title);
        Assert.Equal("158B", saved.ExternalIdentifier);
        Assert.Equal(5, saved.Order);
        Assert.False(saved.IsRequired);
        Assert.Equal(1200, saved.Rating);
    }

    [Fact]
    public async Task Update_KeepingItsOwnOrder_Succeeds()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);

        var response = await _sut.UpdateAsync(problem.Id, CodeforcesRequest(order: 1, title: "Same order"));

        Assert.Equal("Same order", response.Title);
    }

    [Fact]
    public async Task Update_ToAnotherProblemsOrder_ThrowsConflict()
    {
        var (module, _) = await CreateModulesAsync();
        var first = await SeedProblemAsync(module.Id, 1);
        await SeedProblemAsync(module.Id, 2);

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.UpdateAsync(first.Id, CodeforcesRequest(order: 2)));
    }

    [Fact]
    public async Task Update_UnknownProblem_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateAsync(Guid.NewGuid(), CodeforcesRequest()));
    }

    [Fact]
    public async Task Update_InvalidRequest_ThrowsValidation()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.UpdateAsync(problem.Id, CodeforcesRequest(order: 0)));
    }

    // ---- delete --------------------------------------------------------

    [Fact]
    public async Task Delete_RemovesTheProblem()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);

        await _sut.DeleteAsync(problem.Id);

        ClearTracker();
        Assert.Empty(DbContext.Set<ModuleProblem>());
    }

    [Fact]
    public async Task Delete_UnknownProblem_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_WhenALearnerCompletedIt_ThrowsConflictAndKeepsTheProblem()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Learner",
            Email = "learner@test.com",
            PasswordHash = "hash",
            JoinedAt = DateTime.UtcNow
        };
        DbContext.Users.Add(user);
        DbContext.TrackEnrollments.Add(new TrackEnrollment
        {
            UserId = user.Id,
            TrackId = module.TrackId,
            EnrolledAt = DateTimeOffset.UtcNow
        });
        DbContext.UserProgresses.Add(new UserProgress
        {
            UserId = user.Id,
            ModuleId = module.Id,
            TrackId = module.TrackId,
            IsUnlocked = true
        });
        await SaveChangesAsync();

        DbContext.UserProblemCompletions.Add(new UserProblemCompletion(user.Id, problem, DateTime.UtcNow));
        await SaveChangesAsync();
        ClearTracker();

        await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteAsync(problem.Id));

        ClearTracker();
        Assert.Single(DbContext.Set<ModuleProblem>());
    }


    [Fact]
    public async Task Create_GitHubTaskProblem_UnknownTask_ThrowsValidationAndSavesNothing()
    {
        var (module, _) = await CreateModulesAsync();
        var request = new ModuleProblemRequest("T", ProblemKind.GitHubTask, "rest-api", Guid.NewGuid(), 1);

        await Assert.ThrowsAsync<ValidationException>(() => _sut.CreateAsync(module.Id, request));

        Assert.Empty(DbContext.Set<ModuleProblem>());
    }

    [Fact]
    public async Task Create_GitHubTaskProblem_InactiveTask_Succeeds()
    {
        // Decision 42: existence only, IsActive is not a veto.
        var (module, _) = await CreateModulesAsync();
        var task = new GitHubTask { Id = Guid.NewGuid(), TemplateRepository = "org/template", IsActive = false };
        DbContext.Set<GitHubTask>().Add(task);
        await SaveChangesAsync();
        ClearTracker();
        var request = new ModuleProblemRequest("T", ProblemKind.GitHubTask, "rest-api", task.Id, 1);

        var response = await _sut.CreateAsync(module.Id, request);

        Assert.Equal(task.Id, response.GitHubTaskId);
    }

    [Fact]
    public async Task Update_ToAnUnknownGitHubTask_ThrowsValidation()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = await SeedProblemAsync(module.Id, 1);
        var request = new ModuleProblemRequest("T", ProblemKind.GitHubTask, "rest-api", Guid.NewGuid(), 1);

        await Assert.ThrowsAsync<ValidationException>(() => _sut.UpdateAsync(problem.Id, request));
    }
}
