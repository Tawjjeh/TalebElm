using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class ModuleProblemServiceTests : SqliteTestBase
{
    private ModuleProblemService CreateService() => new(new UnitOfWork(DbContext));

    private async Task<(User LearnerA, User LearnerB, Module UnlockedMod, Module LockedMod, Module DraftMod)> SeedScenarioAsync()
    {
        var learnerA = new User { Name = "Learner A", Email = "a@example.test", PasswordHash = "h", Role = UserRole.Student };
        var learnerB = new User { Name = "Learner B", Email = "b@example.test", PasswordHash = "h", Role = UserRole.Student };

        var publishedTrack = new Track { Name = "Published", Description = "Desc", Status = TrackStatus.Published };
        var unlockedMod = new Module { Track = publishedTrack, Title = "M1", Summary = "S1", Order = 1 };
        var lockedMod = new Module { Track = publishedTrack, Title = "M2", Summary = "S2", Order = 2 };

        var draftTrack = new Track { Name = "Draft", Description = "Desc", Status = TrackStatus.Draft };
        var draftMod = new Module { Track = draftTrack, Title = "Draft M1", Summary = "S", Order = 1 };

        DbContext.Users.AddRange(learnerA, learnerB);
        DbContext.Tracks.AddRange(publishedTrack, draftTrack);
        DbContext.Modules.AddRange(unlockedMod, lockedMod, draftMod);
        DbContext.TrackEnrollments.AddRange(
            new TrackEnrollment { User = learnerA, Track = publishedTrack, EnrolledAt = DateTimeOffset.UtcNow },
            new TrackEnrollment { User = learnerB, Track = publishedTrack, EnrolledAt = DateTimeOffset.UtcNow });
        DbContext.UserProgresses.AddRange(
            new UserProgress { User = learnerA, Module = unlockedMod, TrackId = publishedTrack.Id, IsUnlocked = true },
            new UserProgress { User = learnerA, Module = lockedMod, TrackId = publishedTrack.Id, IsUnlocked = false },
            new UserProgress { User = learnerB, Module = unlockedMod, TrackId = publishedTrack.Id, IsUnlocked = true });

        await SaveChangesAsync();
        ClearTracker();
        return (learnerA, learnerB, unlockedMod, lockedMod, draftMod);
    }

    [Fact]
    public async Task GetForModuleAsync_ReturnsOrderedProblemsWithStrictPerLearnerCompletionIsolation()
    {
        var (learnerA, learnerB, unlockedMod, _, _) = await SeedScenarioAsync();

        var ghTask = new GitHubTask { TemplateRepository = "Tawjjeh/task-kv-store", WorkflowFileName = "test.yml" };
        DbContext.GitHubTasks.Add(ghTask);

        var p2 = new ModuleProblem
        {
            ModuleId = unlockedMod.Id,
            Title = "KV Store Task",
            Kind = ProblemKind.GitHubTask,
            ExternalIdentifier = "task-kv-store",
            GitHubTaskId = ghTask.Id,
            Order = 2,
            IsRequired = false
        };
        var p1 = new ModuleProblem
        {
            ModuleId = unlockedMod.Id,
            Title = "Watermelon",
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = "4A",
            Rating = 800,
            Order = 1,
            IsRequired = true
        };
        DbContext.ModuleProblems.AddRange(p2, p1);
        await SaveChangesAsync();

        // Learner A completes p1; Learner B completes p2.
        DbContext.UserProblemCompletions.AddRange(
            new UserProblemCompletion(learnerA.Id, p1, DateTime.UtcNow, externalSubmissionId: "12345"),
            new UserProblemCompletion(learnerB.Id, p2, DateTime.UtcNow, verifiedHeadCommitSha: new string('a', 40)));
        await SaveChangesAsync();
        ClearTracker();

        var service = CreateService();
        var listForA = await service.GetForModuleAsync(unlockedMod.Id, learnerA.Id);
        var listForB = await service.GetForModuleAsync(unlockedMod.Id, learnerB.Id);

        Assert.Equal(2, listForA.Count);
        Assert.Equal([p1.Id, p2.Id], listForA.Select(p => p.Id).ToArray());
        Assert.Equal([1, 2], listForA.Select(p => p.Order).ToArray());
        Assert.True(listForA[0].IsCompleted);
        Assert.False(listForA[1].IsCompleted);
        Assert.Equal(800, listForA[0].Rating);
        Assert.True(listForA[0].IsRequired);
        Assert.False(listForA[1].IsRequired);

        // Learner B sees only their own completion (p2), never Learner A's (p1).
        Assert.False(listForB[0].IsCompleted);
        Assert.True(listForB[1].IsCompleted);
    }

    [Fact]
    public async Task GetForModuleAsync_WhenModuleHasNoProblems_ReturnsEmptyList()
    {
        var (learnerA, _, unlockedMod, _, _) = await SeedScenarioAsync();
        var service = CreateService();

        var result = await service.GetForModuleAsync(unlockedMod.Id, learnerA.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetForModuleAsync_MissingOrDraftModuleThrowsNotFound_LockedOrMissingProgressThrowsForbidden()
    {
        var (learnerA, _, unlockedMod, lockedMod, draftMod) = await SeedScenarioAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetForModuleAsync(Guid.NewGuid(), learnerA.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetForModuleAsync(draftMod.Id, learnerA.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetForModuleAsync(lockedMod.Id, learnerA.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetForModuleAsync(unlockedMod.Id, Guid.NewGuid()));
    }
}
