using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class ModuleProblemRepositoryTests : SqliteTestBase
{
    private readonly ModuleProblemRepository _repository;

    public ModuleProblemRepositoryTests() => _repository = new ModuleProblemRepository(DbContext);

    private async Task<(Module First, Module Second)> CreateModulesAsync()
    {
        var track = new Track
        {
            Id = Guid.NewGuid(),
            Name = "Backend",
            Description = "Backend track"
        };

        DbContext.Tracks.Add(track);
        await SaveChangesAsync();

        var first = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Title = "First", Order = 1 };
        var second = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Title = "Second", Order = 2 };

        DbContext.Modules.AddRange(first, second);
        await SaveChangesAsync();

        return (first, second);
    }

    private static ModuleProblem NewProblem(Guid moduleId, int order, bool isRequired, string? title = null)
        => new()
        {
            Id = Guid.NewGuid(),
            ModuleId = moduleId,
            Title = title ?? $"Problem {order}",
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = $"{order}",
            Order = order,
            IsRequired = isRequired
        };

    private async Task<User> CreateUserAsync(string email)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Learner",
            Email = email,
            PasswordHash = "hash",
            JoinedAt = DateTime.UtcNow
        };

        DbContext.Users.Add(user);
        await SaveChangesAsync();
        return user;
    }

    private static UserProblemCompletion NewCompletion(User user, ModuleProblem problem)
        => new(user.Id, problem, DateTime.UtcNow);

    private async Task EnsureProgressAsync(User user, params Module[] modules)
    {
        var enrolled = new HashSet<Guid>();
        foreach (var module in modules)
        {
            if (enrolled.Add(module.TrackId))
            {
                DbContext.TrackEnrollments.Add(new TrackEnrollment
                {
                    UserId = user.Id,
                    TrackId = module.TrackId,
                    EnrolledAt = DateTimeOffset.UtcNow
                });
            }

            DbContext.UserProgresses.Add(new UserProgress
            {
                UserId = user.Id,
                ModuleId = module.Id,
                TrackId = module.TrackId,
                IsUnlocked = true
            });
        }

        await SaveChangesAsync();
    }

    [Fact]
    public async Task GetByModuleAsync_ReturnsRequiredAndOptionalProblems()
    {
        var (module, _) = await CreateModulesAsync();
        var required = NewProblem(module.Id, 1, isRequired: true);
        var optional = NewProblem(module.Id, 2, isRequired: false);

        DbContext.Set<ModuleProblem>().AddRange(required, optional);
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.GetByModuleAsync(module.Id);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, problem => problem.Id == required.Id);
        Assert.Contains(result, problem => problem.Id == optional.Id);
    }

    [Fact]
    public async Task GetByModuleAsync_ReturnsProblemsOrderedByOrder()
    {
        var (module, _) = await CreateModulesAsync();
        var third = NewProblem(module.Id, 3, isRequired: true);
        var first = NewProblem(module.Id, 1, isRequired: true);
        var second = NewProblem(module.Id, 2, isRequired: false);

        DbContext.Set<ModuleProblem>().AddRange(third, first, second);
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.GetByModuleAsync(module.Id);

        Assert.Equal([1, 2, 3], result.Select(problem => problem.Order));
    }

    [Fact]
    public async Task GetByModuleAsync_ExcludesProblemsFromOtherModules()
    {
        var (module, otherModule) = await CreateModulesAsync();
        var included = NewProblem(module.Id, 1, isRequired: true);
        var excluded = NewProblem(otherModule.Id, 1, isRequired: true);

        DbContext.Set<ModuleProblem>().AddRange(included, excluded);
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.GetByModuleAsync(module.Id);

        Assert.Single(result);
        Assert.Equal(included.Id, result[0].Id);
    }

    [Fact]
    public async Task CountRequiredAsync_CountsOnlyRequiredProblems()
    {
        var (module, otherModule) = await CreateModulesAsync();
        DbContext.Set<ModuleProblem>().AddRange(
            NewProblem(module.Id, 1, isRequired: true),
            NewProblem(module.Id, 2, isRequired: true),
            NewProblem(module.Id, 3, isRequired: false),
            NewProblem(otherModule.Id, 1, isRequired: true));
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.CountRequiredAsync(module.Id);

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task CountRequiredAsync_WhenModuleHasNoProblems_ReturnsZero()
    {
        var result = await _repository.CountRequiredAsync(Guid.NewGuid());

        Assert.Equal(0, result);
    }

    [Fact]
    public async Task GetRequiredProblemCountsAsync_ScopesRequiredTotalsAndCompletionsToOneLearnerAndModule()
    {
        var (firstModule, secondModule) = await CreateModulesAsync();
        var learnerA = await CreateUserAsync("learner-a@test.com");
        var learnerB = await CreateUserAsync("learner-b@test.com");

        var required1 = NewProblem(firstModule.Id, 1, isRequired: true);
        var required2 = NewProblem(firstModule.Id, 2, isRequired: true);
        var optional = NewProblem(firstModule.Id, 3, isRequired: false);
        var otherModuleRequired = NewProblem(secondModule.Id, 1, isRequired: true);

        DbContext.Set<ModuleProblem>().AddRange(required1, required2, optional, otherModuleRequired);
        await SaveChangesAsync();

        await EnsureProgressAsync(learnerA, firstModule, secondModule);
        await EnsureProgressAsync(learnerB, firstModule, secondModule);

        DbContext.UserProblemCompletions.AddRange(
            NewCompletion(learnerA, required1),
            NewCompletion(learnerA, optional),
            NewCompletion(learnerA, otherModuleRequired),
            NewCompletion(learnerB, required1),
            NewCompletion(learnerB, required2),
            NewCompletion(learnerB, otherModuleRequired));
        await SaveChangesAsync();
        ClearTracker();

        var learnerACounts = await _repository.GetRequiredProblemCountsAsync(learnerA.Id);
        var learnerBCounts = await _repository.GetRequiredProblemCountsAsync(learnerB.Id);

        // Optional problems and the other learner's completions are excluded.
        Assert.Equal((Total: 2, Completed: 1), learnerACounts[firstModule.Id]);
        Assert.Equal((Total: 1, Completed: 1), learnerACounts[secondModule.Id]);

        Assert.Equal((Total: 2, Completed: 2), learnerBCounts[firstModule.Id]);
        Assert.Equal((Total: 1, Completed: 1), learnerBCounts[secondModule.Id]);
    }

    [Fact]
    public async Task GetRequiredProblemCountsAsync_WhenLearnerHasNoCompletions_ReturnsZeroCompletedAndOmitsModulesWithoutRequiredProblems()
    {
        var (module, moduleWithoutRequiredProblems) = await CreateModulesAsync();
        var learner = await CreateUserAsync("no-completions@test.com");

        DbContext.Set<ModuleProblem>().AddRange(
            NewProblem(module.Id, 1, isRequired: true),
            NewProblem(module.Id, 2, isRequired: true),
            NewProblem(moduleWithoutRequiredProblems.Id, 1, isRequired: false));
        await SaveChangesAsync();

        await EnsureProgressAsync(learner, module, moduleWithoutRequiredProblems);
        ClearTracker();

        var counts = await _repository.GetRequiredProblemCountsAsync(learner.Id);

        Assert.Equal((Total: 2, Completed: 0), counts[module.Id]);
        Assert.False(counts.ContainsKey(moduleWithoutRequiredProblems.Id));
    }

    [Fact]
    public async Task OrderExistsAsync_WhenAnotherProblemUsesTheOrder_ReturnsTrue()
    {
        var (module, _) = await CreateModulesAsync();
        DbContext.Set<ModuleProblem>().Add(NewProblem(module.Id, 1, isRequired: true));
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.OrderExistsAsync(module.Id, 1);

        Assert.True(result);
    }

    [Fact]
    public async Task OrderExistsAsync_ForAFreeOrderOrAnotherModule_ReturnsFalse()
    {
        var (module, otherModule) = await CreateModulesAsync();
        DbContext.Set<ModuleProblem>().Add(NewProblem(otherModule.Id, 1, isRequired: true));
        await SaveChangesAsync();
        ClearTracker();

        Assert.False(await _repository.OrderExistsAsync(module.Id, 1)); // same order, other module
        Assert.False(await _repository.OrderExistsAsync(module.Id, 2)); // unused order
    }

    [Fact]
    public async Task OrderExistsAsync_ExcludesTheProblemBeingUpdated()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = NewProblem(module.Id, 1, isRequired: true);
        DbContext.Set<ModuleProblem>().Add(problem);
        await SaveChangesAsync();
        ClearTracker();

        Assert.False(await _repository.OrderExistsAsync(module.Id, 1, excludeProblemId: problem.Id));
        Assert.True(await _repository.OrderExistsAsync(module.Id, 1, excludeProblemId: Guid.NewGuid()));
    }

    [Fact]
    public async Task Remove_DeletesTheProblemOnSave()
    {
        var (module, _) = await CreateModulesAsync();
        var problem = NewProblem(module.Id, 1, isRequired: true);
        DbContext.Set<ModuleProblem>().Add(problem);
        await SaveChangesAsync();

        var tracked = await _repository.GetByIdAsync(problem.Id);
        _repository.Remove(tracked!);
        await SaveChangesAsync();
        ClearTracker();

        Assert.Null(await _repository.GetByIdAsync(problem.Id));

    }
}
