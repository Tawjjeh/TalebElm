using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class UserProblemCompletionRepositoryTests : SqliteTestBase
{
    private readonly UserProblemCompletionRepository _repository;

    public UserProblemCompletionRepositoryTests() => _repository = new UserProblemCompletionRepository(DbContext);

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

    private async Task<ModuleProblem> AddProblemAsync(Guid moduleId, int order, bool isRequired = true)
    {
        var problem = new ModuleProblem
        {
            Id = Guid.NewGuid(),
            ModuleId = moduleId,
            Title = $"Problem {order}",
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = $"{order}",
            Order = order,
            IsRequired = isRequired
        };

        DbContext.Set<ModuleProblem>().Add(problem);
        await SaveChangesAsync();
        return problem;
    }

    private static UserProblemCompletion NewCompletion(Guid userId, ModuleProblem problem)
        => new(userId, problem, DateTime.UtcNow);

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
    public async Task GetByUserAndProblemAsync_ReturnsMatchingCompletion()
    {
        var user = await CreateUserAsync("first@test.com");
        var (module, _) = await CreateModulesAsync();
        var problem = await AddProblemAsync(module.Id, 1);
        await EnsureProgressAsync(user, module);
        var completion = NewCompletion(user.Id, problem);

        DbContext.UserProblemCompletions.Add(completion);
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.GetByUserAndProblemAsync(user.Id, problem.Id);

        Assert.NotNull(result);
        Assert.Equal(completion.Id, result.Id);
        Assert.Equal(user.Id, result.UserId);
        Assert.Equal(problem.Id, result.ModuleProblemId);
    }

    [Fact]
    public async Task GetByUserAndProblemAsync_WhenCompletionIsMissing_ReturnsNull()
    {
        var user = await CreateUserAsync("second@test.com");
        var (module, _) = await CreateModulesAsync();
        var problem = await AddProblemAsync(module.Id, 1);

        var result = await _repository.GetByUserAndProblemAsync(user.Id, problem.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task CountForUserInModuleAsync_CountsOnlyTheSpecifiedUsersCompletionsInTheModule()
    {
        var firstUser = await CreateUserAsync("third@test.com");
        var secondUser = await CreateUserAsync("fourth@test.com");
        var (module, otherModule) = await CreateModulesAsync();
        var firstProblem = await AddProblemAsync(module.Id, 1);
        var secondProblem = await AddProblemAsync(module.Id, 2);
        var otherModuleProblem = await AddProblemAsync(otherModule.Id, 1);
        await EnsureProgressAsync(firstUser, module, otherModule);
        await EnsureProgressAsync(secondUser, module);

        DbContext.UserProblemCompletions.AddRange(
            NewCompletion(firstUser.Id, firstProblem),
            NewCompletion(firstUser.Id, secondProblem),
            NewCompletion(firstUser.Id, otherModuleProblem),
            NewCompletion(secondUser.Id, firstProblem));
        await SaveChangesAsync();
        ClearTracker();

        var firstUserCount = await _repository.CountForUserInModuleAsync(firstUser.Id, module.Id);
        var secondUserCount = await _repository.CountForUserInModuleAsync(secondUser.Id, module.Id);

        Assert.Equal(2, firstUserCount);
        Assert.Equal(1, secondUserCount);
    }

    [Fact]
    public async Task CountForUserInModuleAsync_WhenNoCompletionsExist_ReturnsZero()
    {
        var user = await CreateUserAsync("fifth@test.com");
        var (module, _) = await CreateModulesAsync();

        var result = await _repository.CountForUserInModuleAsync(user.Id, module.Id);

        Assert.Equal(0, result);
    }

    [Fact]
    public async Task DuplicateCompletion_IsRejectedAndDoesNotInflateTheCount()
    {
        var user = await CreateUserAsync("sixth@test.com");
        var (module, _) = await CreateModulesAsync();
        var problem = await AddProblemAsync(module.Id, 1);
        await EnsureProgressAsync(user, module);

        await _repository.AddAsync(NewCompletion(user.Id, problem));
        await SaveChangesAsync();

        await _repository.AddAsync(NewCompletion(user.Id, problem));
        await Assert.ThrowsAsync<DbUpdateException>(SaveChangesAsync);
        ClearTracker();

        var count = await _repository.CountForUserInModuleAsync(user.Id, module.Id);

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task CountRequiredCompletedAsync_IgnoresOptionalProblemsAndOtherUsers()
    {
        var user = await CreateUserAsync("seventh@test.com");
        var otherUser = await CreateUserAsync("eighth@test.com");
        var (module, otherModule) = await CreateModulesAsync();
        var required1 = await AddProblemAsync(module.Id, 1);
        var required2 = await AddProblemAsync(module.Id, 2);
        var optional = await AddProblemAsync(module.Id, 3, isRequired: false);
        var otherModuleRequired = await AddProblemAsync(otherModule.Id, 1);
        await EnsureProgressAsync(user, module, otherModule);
        await EnsureProgressAsync(otherUser, module);

        DbContext.UserProblemCompletions.AddRange(
            NewCompletion(user.Id, required1),
            NewCompletion(user.Id, optional),
            NewCompletion(user.Id, otherModuleRequired),
            NewCompletion(otherUser.Id, required1),
            NewCompletion(otherUser.Id, required2));
        await SaveChangesAsync();
        ClearTracker();

        var count = await _repository.CountRequiredCompletedAsync(user.Id, module.Id);

        // Only required1 counts: the optional problem, the other Module and the other user are ignored.
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task CountRequiredCompletedAsync_WhenNoCompletionsExist_ReturnsZero()
    {
        var user = await CreateUserAsync("ninth@test.com");
        var (module, _) = await CreateModulesAsync();
        await AddProblemAsync(module.Id, 1);

        var count = await _repository.CountRequiredCompletedAsync(user.Id, module.Id);

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task GetByUserAndModuleAsync_ReturnsOnlyThatUsersCompletionsInTheModule()
    {
        var user = await CreateUserAsync("tenth@test.com");
        var otherUser = await CreateUserAsync("eleventh@test.com");
        var (module, otherModule) = await CreateModulesAsync();
        var firstProblem = await AddProblemAsync(module.Id, 1);
        var secondProblem = await AddProblemAsync(module.Id, 2);
        var otherModuleProblem = await AddProblemAsync(otherModule.Id, 1);
        await EnsureProgressAsync(user, module, otherModule);
        await EnsureProgressAsync(otherUser, module);

        DbContext.UserProblemCompletions.AddRange(
            NewCompletion(user.Id, firstProblem),
            NewCompletion(user.Id, secondProblem),
            NewCompletion(user.Id, otherModuleProblem),
            NewCompletion(otherUser.Id, firstProblem));
        await SaveChangesAsync();
        ClearTracker();

        var result = await _repository.GetByUserAndModuleAsync(user.Id, module.Id);

        Assert.Equal(2, result.Count);
        Assert.All(result, completion => Assert.Equal(user.Id, completion.UserId));
        Assert.Equal(
            new[] { firstProblem.Id, secondProblem.Id }.OrderBy(id => id),
            result.Select(completion => completion.ModuleProblemId).OrderBy(id => id));
    }
}
