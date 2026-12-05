using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class UserProgressServiceTests
{
    [Fact]
    public async Task GetMyProgressAsync_UsesUserScopedRepositoryQuery()
    {
        var userId = Guid.NewGuid();
        var rows = new List<UserProgress>
        {
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = false, Score = 0 },
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = true, Score = 10 }
        };

        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetMyProgressAsync(userId);

        Assert.Equal(
            rows.Select(p => p.ModuleId).ToArray(),
            result.Select(p => p.ModuleId).ToArray());

        repository.Verify(
            r => r.GetByUserAsync(userId, It.IsAny<CancellationToken>()),
            Times.Once);

        repository.Verify(
            r => r.GetAllAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByTrackAsync_ReturnsModuleProgressInOrder()
    {
        var userId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var rows = new List<UserProgress>
        {
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = true, Score = 70 }
        };
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAndTrackAsync(userId, trackId, It.IsAny<CancellationToken>())).ReturnsAsync(rows);
        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(trackId, It.IsAny<CancellationToken>())).ReturnsAsync(new Track { Id = trackId });
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetByTrackAsync(userId, trackId);

        Assert.Single(result);
        Assert.True(result[0].PassedExam);
    }

    [Fact]
    public async Task GetByTrackAsync_WhenTrackDoesNotExist_ThrowsNotFound()
    {
        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Track?)null);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByTrackAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task GetMyProgressAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAsync(It.IsAny<Guid>(), cts.Token))
            .ThrowsAsync(new OperationCanceledException(cts.Token));
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GetMyProgressAsync(Guid.NewGuid(), cts.Token));
    }

    [Fact]
    public async Task GetByTrackAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var trackId = Guid.NewGuid();

        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Track { Id = trackId });

        // The exact token instance must reach the repository; a different
        // token ( CancellationToken.None) leaves this setup unmatched.
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAndTrackAsync(It.IsAny<Guid>(), trackId, cts.Token))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GetByTrackAsync(Guid.NewGuid(), trackId, cts.Token));
    }

    #region AdminUnlockAsync_Method_Tests

    private readonly Guid _adminId = Guid.NewGuid();
    private readonly Guid _learnerId = Guid.NewGuid();
    private readonly Guid _moduleId = Guid.NewGuid();
    private readonly Guid _trackId = Guid.NewGuid();

    private (Mock<IUnitOfWork> UnitOfWork, Mock<IUserRepository> Users, Mock<IModuleRepository> Modules, Mock<IUserProgressRepository> Progresses, Mock<ITrackEnrollmentRepository> Enrollments) ArrangeUnlock(
        User? learner, Module? module, UserProgress? progress, bool enrolled = true)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(_learnerId, It.IsAny<CancellationToken>())).ReturnsAsync(learner);
        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(_moduleId, It.IsAny<CancellationToken>())).ReturnsAsync(module);
        var progresses = new Mock<IUserProgressRepository>();
        progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _moduleId, It.IsAny<CancellationToken>())).ReturnsAsync(progress);
        var enrollments = new Mock<ITrackEnrollmentRepository>();
        enrollments.Setup(r => r.ExistsAsync(_learnerId, _trackId, It.IsAny<CancellationToken>())).ReturnsAsync(enrolled);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Users).Returns(users.Object);
        unitOfWork.Setup(u => u.Modules).Returns(modules.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(progresses.Object);
        unitOfWork.Setup(u => u.TrackEnrollments).Returns(enrollments.Object);
        return (unitOfWork, users, modules, progresses, enrollments);
    }

    private static User StudentLearner(Guid id) => new()
    {
        Id = id, Name = "Learner", Email = "learner@test.com", PasswordHash = "hash", Role = UserRole.Student
    };

    [Fact]
    public async Task AdminUnlockAsync_WhenProgressMissing_CreatesEnrollmentAndUnlockedRow()
    {
        var (unitOfWork, _, _, progresses, enrollments) = ArrangeUnlock(
            StudentLearner(_learnerId), new Module { Id = _moduleId, TrackId = _trackId }, progress: null, enrolled: false);
        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId));

        Assert.Equal(_moduleId, result.ModuleId);
        Assert.True(result.IsUnlocked);
        Assert.False(result.PassedExam);
        Assert.Equal(0, result.Score);
        enrollments.Verify(r => r.AddAsync(
            It.Is<TrackEnrollment>(e => e.UserId == _learnerId && e.TrackId == _trackId),
            It.IsAny<CancellationToken>()), Times.Once);
        progresses.Verify(r => r.AddAsync(
            It.Is<UserProgress>(p => p.UserId == _learnerId && p.ModuleId == _moduleId && p.TrackId == _trackId
                && p.IsUnlocked && !p.PassedExam && p.Score == 0 && !p.CompletedRequiredProblems),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenProgressMissingAndLearnerEnrolled_CreatesProgressWithTrack()
    {
        var (unitOfWork, _, _, progresses, enrollments) = ArrangeUnlock(
            StudentLearner(_learnerId), new Module { Id = _moduleId, TrackId = _trackId }, progress: null);
        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId));

        Assert.True(result.IsUnlocked);
        enrollments.Verify(r => r.AddAsync(It.IsAny<TrackEnrollment>(), It.IsAny<CancellationToken>()), Times.Never);
        progresses.Verify(r => r.AddAsync(
            It.Is<UserProgress>(p => p.ModuleId == _moduleId && p.TrackId == _trackId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenLocked_UnlocksLeavingScoreAndFlagsUntouched()
    {
        var existing = new UserProgress
        {
            UserId = _learnerId, ModuleId = _moduleId,
            IsUnlocked = false, PassedExam = true, Score = 85, CompletedRequiredProblems = true
        };
        var (unitOfWork, _, _, progresses, _) = ArrangeUnlock(
            StudentLearner(_learnerId), new Module { Id = _moduleId, TrackId = _trackId }, existing);
        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId));

        Assert.True(existing.IsUnlocked);
        Assert.Equal(85, existing.Score);
        Assert.True(existing.PassedExam);
        Assert.True(existing.CompletedRequiredProblems);
        Assert.Equal(85, result.Score);
        progresses.Verify(r => r.AddAsync(It.IsAny<UserProgress>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenAlreadyUnlocked_IsIdempotentNoOp()
    {
        var existing = new UserProgress
        {
            UserId = _learnerId, ModuleId = _moduleId,
            IsUnlocked = true, PassedExam = false, Score = 40, CompletedRequiredProblems = false
        };
        var (unitOfWork, _, _, progresses, _) = ArrangeUnlock(
            StudentLearner(_learnerId), new Module { Id = _moduleId, TrackId = _trackId }, existing);
        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId));

        Assert.True(result.IsUnlocked);
        Assert.Equal(40, result.Score);
        Assert.False(result.PassedExam);
        progresses.Verify(r => r.AddAsync(It.IsAny<UserProgress>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenLearnerMissing_ThrowsNotFoundException()
    {
        var (unitOfWork, _, _, _, _) = ArrangeUnlock(
            learner: null, new Module { Id = _moduleId, TrackId = _trackId }, progress: null);
        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId)));
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenLearnerIsNotStudent_ThrowsNotFoundException()
    {
        var admin = new User
        {
            Id = _learnerId, Name = "Admin", Email = "admin@test.com", PasswordHash = "hash", Role = UserRole.Admin
        };
        var (unitOfWork, _, _, _, _) = ArrangeUnlock(
            admin, new Module { Id = _moduleId, TrackId = _trackId }, progress: null);
        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId)));
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminUnlockAsync_WhenModuleMissing_ThrowsNotFoundException()
    {
        var (unitOfWork, _, _, _, _) = ArrangeUnlock(
            StudentLearner(_learnerId), module: null, progress: null);
        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId)));
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminUnlockAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var (unitOfWork, users, modules, progresses, _) = ArrangeUnlock(
            StudentLearner(_learnerId), new Module { Id = _moduleId, TrackId = _trackId }, progress: null);
        users.Setup(r => r.GetByIdAsync(_learnerId, cts.Token)).ReturnsAsync(StudentLearner(_learnerId));
        modules.Setup(r => r.GetByIdAsync(_moduleId, cts.Token)).ReturnsAsync(new Module { Id = _moduleId, TrackId = _trackId });
        progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _moduleId, cts.Token)).ReturnsAsync((UserProgress?)null);
        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.AdminUnlockAsync(_adminId, new AdminUnlockModuleRequest(_learnerId, _moduleId), cts.Token);

        Assert.True(result.IsUnlocked);
        users.Verify(r => r.GetByIdAsync(_learnerId, cts.Token), Times.Once);
        modules.Verify(r => r.GetByIdAsync(_moduleId, cts.Token), Times.Once);
        progresses.Verify(r => r.GetByUserAndModuleAsync(_learnerId, _moduleId, cts.Token), Times.Once);
    }
    #endregion
}
