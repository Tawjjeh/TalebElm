using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.IntegrationTests;

public class ModuleProblemVerificationTests : SqliteTestBase
{
    [Fact]
    public async Task PassingVerification_PersistsIntegrityAndUnlocksNextModule()
    {
        var setup = Setup(new(true, VerificationFailureReason.None, Guid.NewGuid(), new string('a', 40)));
        var result = await setup.Service.VerifyAsync(setup.User.Id, setup.Problem.Id, "owner/repo");
        Assert.True(result.Success);
        var completion = DbContext.UserProblemCompletions.Single();
        Assert.Equal(result.TaskVersionId, completion.TaskVersionId);
        Assert.Equal(result.VerifiedHeadCommitSha, completion.VerifiedHeadCommitSha);
        Assert.True(DbContext.UserProgresses.Single(p => p.ModuleId == setup.Next.Id).IsUnlocked);
    }

    [Theory]
    [InlineData(VerificationFailureReason.TemplateProvenanceMismatch)]
    [InlineData(VerificationFailureReason.RepositoryNotOwnedByUser)]
    [InlineData(VerificationFailureReason.TaskVersionRetired)]
    [InlineData(VerificationFailureReason.ProviderUnavailable)]
    public async Task FailedVerification_DoesNotWriteOrUnlock(VerificationFailureReason reason)
    {
        var setup = Setup(new(false, reason, null, null));
        var result = await setup.Service.VerifyAsync(setup.User.Id, setup.Problem.Id, "owner/repo");
        Assert.False(result.Success);
        Assert.Empty(DbContext.UserProblemCompletions);
        Assert.Empty(DbContext.UserProgresses.Where(p => p.ModuleId == setup.Next.Id));
    }

    [Fact]
    public async Task LockedModule_IsForbiddenBeforeVerification()
    {
        var setup = Setup(new(true, VerificationFailureReason.None, Guid.NewGuid(), new string('a', 40)), unlocked: false);
        await Assert.ThrowsAsync<ForbiddenException>(() => setup.Service.VerifyAsync(setup.User.Id, setup.Problem.Id, "owner/repo"));
        Assert.Equal(0, setup.Verifier.Calls);
        Assert.Empty(DbContext.UserProblemCompletions);
    }

    [Fact]
    public async Task InvalidRepository_IsRejectedBeforeVerification()
    {
        var setup = Setup(new(true, VerificationFailureReason.None, Guid.NewGuid(), new string('a', 40)));
        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() => setup.Service.VerifyAsync(setup.User.Id, setup.Problem.Id, "not-a-repository"));
        Assert.Equal(0, setup.Verifier.Calls);
    }

    private (ModuleProblemVerificationService Service, FakeVerifier Verifier, User User, ModuleProblem Problem, Module Next) Setup(VerificationOutcome outcome, bool unlocked = true)
    {
        var track = new Track { Name = "Track", Description = "Track", Status = TrackStatus.Published };
        var module = new Module { Track = track, Title = "One", Order = 1 };
        var next = new Module { Track = track, Title = "Two", Order = 2 };
        var user = new User { Name = "Learner", Email = "learner@test.test", PasswordHash = "hash", JoinedAt = DateTime.UtcNow };
        var task = new GitHubTask { TemplateRepository = "official/template", WorkflowFileName = "test.yml" };
        var problem = new ModuleProblem { Module = module, Title = "Task", Kind = ProblemKind.GitHubTask, GitHubTask = task };
        DbContext.Tracks.Add(track);
        DbContext.Modules.AddRange(module, next);
        DbContext.Users.Add(user);
        DbContext.TrackEnrollments.Add(new TrackEnrollment { User = user, Track = track });
        DbContext.ModuleProblems.Add(problem);
        DbContext.UserProgresses.Add(new UserProgress { User = user, Module = module, TrackId = track.Id, IsUnlocked = unlocked });
        DbContext.SaveChanges();
        ClearTracker();
        var unitOfWork = new UnitOfWork(DbContext);
        var verifier = new FakeVerifier(outcome);
        var problemVerifier = new ProblemVerifier(unitOfWork, verifier);
        var service = new ModuleProblemVerificationService(unitOfWork, problemVerifier, new ProgressionService(unitOfWork), new ModuleProblemRequestDTOValidator());
        return (service, verifier, user, problem, next);
    }

    private sealed class FakeVerifier(VerificationOutcome outcome) : ITaskVerificationService
    {
        public int Calls { get; private set; }
        public Task<VerificationOutcome> VerifyRepositoryAsync(Guid userId, Guid gitHubTaskId, string repositoryName, string? requiredJobName = null, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(outcome);
        }
    }
}
