using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class CapstoneVerificationServiceTests
{
    private const string RepoName = "capstone-repo";
    private const string RepoUrl = "https://github.com/user/capstone-repo";
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private sealed class Fixture
    {
        public Guid UserId { get; } = Guid.NewGuid();
        public Guid ProjectId { get; } = Guid.NewGuid();
        public Guid TaskId { get; } = Guid.NewGuid();
        public ProjectMilestone Milestone { get; }
        public ProjectMilestone? Previous { get; }

        public Mock<IProjectMilestoneRepository> Milestones { get; } = new();
        public Mock<IUserMilestoneProgressRepository> MilestoneProgress { get; } = new();
        public Mock<IUserProgressRepository> ModuleProgress { get; } = new();
        public Mock<ITaskVerificationService> Verifier { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public Fixture(int order = 1, Guid? moduleId = null)
        {
            Milestone = new ProjectMilestone
            {
                Id = Guid.NewGuid(),
                ProjectId = ProjectId,
                ModuleId = moduleId,
                Order = order,
                WorkflowJobName = "milestone-" + order,
                Project = new CapstoneProject { Id = ProjectId, TaskId = TaskId }
            };

            Milestones.Setup(m => m.GetWithProjectAsync(Milestone.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Milestone);

            if (order > 1)
            {
                Previous = new ProjectMilestone { Id = Guid.NewGuid(), ProjectId = ProjectId, Order = order - 1 };
                Milestones.Setup(m => m.GetByOrderAsync(ProjectId, order - 1, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Previous);
            }

            UnitOfWork.Setup(u => u.ProjectMilestones).Returns(Milestones.Object);
            UnitOfWork.Setup(u => u.UserMilestoneProgresses).Returns(MilestoneProgress.Object);
            UnitOfWork.Setup(u => u.UserProgresses).Returns(ModuleProgress.Object);
        }

        public Fixture PreviousCompleted(bool completed = true)
        {
            MilestoneProgress.Setup(p => p.GetByUserIdAndMilestoneIdAsync(UserId, Previous!.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UserMilestoneProgress { UserId = UserId, MilestoneId = Previous.Id, IsCompleted = completed });
            return this;
        }

        public Fixture ModuleUnlocked(bool unlocked)
        {
            ModuleProgress.Setup(p => p.GetByUserAndModuleAsync(UserId, Milestone.ModuleId!.Value, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UserProgress { UserId = UserId, ModuleId = Milestone.ModuleId.Value, IsUnlocked = unlocked });
            return this;
        }

        public Fixture VerifierReturns(VerificationOutcome outcome)
        {
            Verifier.Setup(v => v.VerifyRepositoryAsync(
                    UserId, TaskId, RepoName, Milestone.WorkflowJobName, It.IsAny<CancellationToken>()))
                .ReturnsAsync(outcome);
            return this;
        }

        public CapstoneVerificationService CreateService() => new(UnitOfWork.Object, Verifier.Object);

        public Task<MilestoneVerificationResponse> VerifyAsync(CancellationToken ct = default)
            => CreateService().VerifyMilestoneAsync(UserId, Milestone.Id, RepoName, RepoUrl, ct);

        public void VerifyNothingWritten()
        {
            MilestoneProgress.Verify(
                p => p.AddAsync(It.IsAny<UserMilestoneProgress>(), It.IsAny<CancellationToken>()), Times.Never);
            UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        public void VerifierNeverCalled() =>
            Verifier.Verify(v => v.VerifyRepositoryAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
    }

    private static VerificationOutcome Pass() =>
        new(true, VerificationFailureReason.None, Guid.NewGuid(), Sha);

    private static VerificationOutcome Fail(VerificationFailureReason reason) =>
        new(false, reason, null, null);

    [Fact]
    public async Task VerifyMilestoneAsync_WhenMilestoneDoesNotExist_ThrowsNotFound()
    {
        var f = new Fixture();
        var service = f.CreateService();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.VerifyMilestoneAsync(f.UserId, Guid.NewGuid(), RepoName, RepoUrl));
        f.VerifierNeverCalled();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenPreviousMilestoneHasNoProgress_ThrowsForbidden()
    {
        var f = new Fixture(order: 2);

        await Assert.ThrowsAsync<ForbiddenException>(() => f.VerifyAsync());

        f.VerifierNeverCalled();
        f.VerifyNothingWritten();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenPreviousMilestoneNotCompleted_ThrowsForbidden()
    {
        var f = new Fixture(order: 2).PreviousCompleted(false);

        await Assert.ThrowsAsync<ForbiddenException>(() => f.VerifyAsync());

        f.VerifierNeverCalled();
        f.VerifyNothingWritten();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_FirstMilestone_DoesNotCheckPrevious()
    {
        var f = new Fixture(order: 1).VerifierReturns(Pass());

        var result = await f.VerifyAsync();

        Assert.True(result.Passed);
        f.Milestones.Verify(
            m => m.GetByOrderAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenModuleHasNoProgress_ThrowsForbidden()
    {
        var f = new Fixture(moduleId: Guid.NewGuid());

        await Assert.ThrowsAsync<ForbiddenException>(() => f.VerifyAsync());

        f.VerifierNeverCalled();
        f.VerifyNothingWritten();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenModuleLocked_ThrowsForbidden()
    {
        var f = new Fixture(moduleId: Guid.NewGuid()).ModuleUnlocked(false);

        await Assert.ThrowsAsync<ForbiddenException>(() => f.VerifyAsync());

        f.VerifierNeverCalled();
        f.VerifyNothingWritten();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenModuleUnlocked_Proceeds()
    {
        var f = new Fixture(moduleId: Guid.NewGuid()).ModuleUnlocked(true).VerifierReturns(Pass());

        var result = await f.VerifyAsync();

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_WhenNoModuleId_DoesNotCheckModuleProgress()
    {
        var f = new Fixture(moduleId: null).VerifierReturns(Pass());

        await f.VerifyAsync();

        f.ModuleProgress.Verify(
            p => p.GetByUserAndModuleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_OnPass_CreatesProgressAndSavesOnce()
    {
        var f = new Fixture().VerifierReturns(Pass());
        UserMilestoneProgress? added = null;
        f.MilestoneProgress
            .Setup(p => p.AddAsync(It.IsAny<UserMilestoneProgress>(), It.IsAny<CancellationToken>()))
            .Callback<UserMilestoneProgress, CancellationToken>((p, _) => added = p)
            .Returns(Task.CompletedTask);

        var before = DateTime.UtcNow;
        var result = await f.VerifyAsync();

        Assert.True(result.Passed);
        Assert.Equal(VerificationFailureReason.None, result.Reason);
        Assert.NotNull(added);
        Assert.Equal(f.UserId, added!.UserId);
        Assert.Equal(f.Milestone.Id, added.MilestoneId);
        Assert.True(added.IsCompleted);
        Assert.Equal(RepoUrl, added.RepositoryUrl);
        Assert.Equal(Sha, added.HeadCommitSha);
        Assert.True(added.CompletedAtUtc >= before);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_OnPass_WithExistingRow_UpdatesIdempotently()
    {
        var f = new Fixture().VerifierReturns(Pass());
        var completedAt = DateTime.UtcNow.AddDays(-3);
        var existing = new UserMilestoneProgress
        {
            UserId = f.UserId,
            MilestoneId = f.Milestone.Id,
            IsCompleted = true,
            CompletedAtUtc = completedAt,
            RepositoryUrl = "https://github.com/user/old",
            HeadCommitSha = new string('a', 40)
        };
        f.MilestoneProgress.Setup(p => p.GetByUserIdAndMilestoneIdAsync(f.UserId, f.Milestone.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await f.VerifyAsync();

        Assert.True(result.Passed);
        Assert.True(existing.IsCompleted);
        Assert.Equal(completedAt, existing.CompletedAtUtc);
        Assert.Equal(RepoUrl, existing.RepositoryUrl);
        Assert.Equal(Sha, existing.HeadCommitSha);
        f.MilestoneProgress.Verify(
            p => p.AddAsync(It.IsAny<UserMilestoneProgress>(), It.IsAny<CancellationToken>()), Times.Never);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_OnPass_WithIncompleteExistingRow_SetsCompletedAt()
    {
        var f = new Fixture().VerifierReturns(Pass());
        var existing = new UserMilestoneProgress { UserId = f.UserId, MilestoneId = f.Milestone.Id, IsCompleted = false };
        f.MilestoneProgress.Setup(p => p.GetByUserIdAndMilestoneIdAsync(f.UserId, f.Milestone.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        await f.VerifyAsync();

        Assert.True(existing.IsCompleted);
        Assert.NotNull(existing.CompletedAtUtc);
    }

    [Theory]
    [InlineData(VerificationFailureReason.InvalidRepository)]
    [InlineData(VerificationFailureReason.JobNotFound)]
    [InlineData(VerificationFailureReason.ProblemNotFound)]
    [InlineData(VerificationFailureReason.TaskVersionRetired)]
    [InlineData(VerificationFailureReason.TemplateProvenanceMismatch)]
    [InlineData(VerificationFailureReason.WorkflowNotSucceeded)]
    public async Task VerifyMilestoneAsync_OnFailure_ReturnsReasonAndWritesNothing(VerificationFailureReason reason)
    {
        var f = new Fixture().VerifierReturns(Fail(reason));

        var result = await f.VerifyAsync();

        Assert.False(result.Passed);
        Assert.Equal(reason, result.Reason);
        f.VerifyNothingWritten();
    }

    [Fact]
    public async Task VerifyMilestoneAsync_UsesTheMilestonesOwnJobName()
    {
        var f = new Fixture(order: 1).VerifierReturns(Pass());

        await f.VerifyAsync();

        f.Verifier.Verify(v => v.VerifyRepositoryAsync(
            f.UserId, f.TaskId, RepoName, f.Milestone.WorkflowJobName, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyMilestoneAsync_ForwardsCancellationTokenToVerifierAndSave()
    {
        using var cts = new CancellationTokenSource();
        var f = new Fixture();
        f.Verifier.Setup(v => v.VerifyRepositoryAsync(
                f.UserId, f.TaskId, RepoName, f.Milestone.WorkflowJobName, cts.Token))
            .ReturnsAsync(Pass());

        await f.VerifyAsync(cts.Token);

        f.UnitOfWork.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }
}
