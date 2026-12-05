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
    // ---- helpers -------------------------------------------------------

    private static Mock<IUnitOfWork> CreateUnitOfWork(
        List<UserProgress> progressRows,
        Guid? trackId = null,
        List<ModuleProblem>? problems = null,
        List<UserProblemCompletion>? completions = null)
    {
        var progressRepo = new Mock<IUserProgressRepository>();
        progressRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(progressRows);
        progressRepo.Setup(r => r.GetByUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(progressRows);
        progressRepo.Setup(r => r.GetByUserAndTrackAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(progressRows);

        var problemRepo = new Mock<IModuleProblemRepository>();
        problemRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(problems ?? new List<ModuleProblem>());

        var completionRepo = new Mock<IUserProblemCompletionRepository>();
        completionRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(completions ?? new List<UserProblemCompletion>());

        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Track { Id = trackId ?? Guid.NewGuid() });

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(progressRepo.Object);
        unitOfWork.Setup(u => u.ModuleProblems).Returns(problemRepo.Object);
        unitOfWork.Setup(u => u.UserProblemCompletions).Returns(completionRepo.Object);
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        return unitOfWork;
    }

    private static ModuleProblem Problem(Guid moduleId, bool isRequired = true) =>
        new() { Id = Guid.NewGuid(), ModuleId = moduleId, IsRequired = isRequired };

    private static UserProblemCompletion Completion(Guid userId, ModuleProblem problem) =>
        new(userId, problem, DateTime.UtcNow);

    // `required` required problems; the user has completed the first `completed` of them.
    private static (List<ModuleProblem> Problems, List<UserProblemCompletion> Completions) Scenario(
        Guid userId, Guid moduleId, int required, int completed)
    {
        var problems = Enumerable.Range(0, required).Select(_ => Problem(moduleId)).ToList();
        var completions = problems.Take(completed).Select(p => Completion(userId, p)).ToList();
        return (problems, completions);
    }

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

        var problemRepo = new Mock<IModuleProblemRepository>();
        problemRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ModuleProblem>());
        var completionRepo = new Mock<IUserProblemCompletionRepository>();
        completionRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UserProblemCompletion>());

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);
        unitOfWork.Setup(u => u.ModuleProblems).Returns(problemRepo.Object);
        unitOfWork.Setup(u => u.UserProblemCompletions).Returns(completionRepo.Object);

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
        var unitOfWork = CreateUnitOfWork(rows, trackId);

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

    [Theory]
    [InlineData(0, 0)] // none required
    [InlineData(3, 1)] // partial
    [InlineData(3, 3)] // full
    public async Task GetMyProgressAsync_ComputesRequiredProblemCounts(int required, int completed)
    {
        var userId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var (problems, completions) = Scenario(userId, moduleId, required, completed);
        var rows = new List<UserProgress> { new() { UserId = userId, ModuleId = moduleId } };
        var service = new UserProgressService(CreateUnitOfWork(rows, null, problems, completions).Object);

        var item = Assert.Single(await service.GetMyProgressAsync(userId));

        Assert.Equal(required, item.RequiredProblemsTotal);
        Assert.Equal(completed, item.RequiredProblemsCompleted);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 1)]
    [InlineData(3, 3)]
    public async Task GetByTrackAsync_ComputesRequiredProblemCounts(int required, int completed)
    {
        var userId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var (problems, completions) = Scenario(userId, moduleId, required, completed);
        var rows = new List<UserProgress> { new() { UserId = userId, ModuleId = moduleId } };
        var service = new UserProgressService(CreateUnitOfWork(rows, trackId, problems, completions).Object);

        var item = Assert.Single(await service.GetByTrackAsync(userId, trackId));

        Assert.Equal(required, item.RequiredProblemsTotal);
        Assert.Equal(completed, item.RequiredProblemsCompleted);
    }

    [Fact]
    public async Task GetMyProgressAsync_IgnoresOptionalProblemsAndOtherUsersCompletions()
    {
        var userId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var required = Problem(moduleId);
        var optional = Problem(moduleId, isRequired: false);
        var rows = new List<UserProgress> { new() { UserId = userId, ModuleId = moduleId } };
        var completions = new List<UserProblemCompletion>
        {
            Completion(userId, optional),          // optional: not counted
            Completion(Guid.NewGuid(), required)   // someone else's: not counted
        };
        var service = new UserProgressService(
            CreateUnitOfWork(rows, null, new List<ModuleProblem> { required, optional }, completions).Object);

        var item = Assert.Single(await service.GetMyProgressAsync(userId));

        Assert.Equal(1, item.RequiredProblemsTotal);
        Assert.Equal(0, item.RequiredProblemsCompleted);
    }

    [Fact]
    public async Task GetMyProgressAsync_NewRequiredProblemAdded_DoesNotRelockUser()
    {
        var userId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var (problems, completions) = Scenario(userId, moduleId, required: 2, completed: 2);
        problems.Add(Problem(moduleId)); // a new required problem is added later: now 2/3

        var progress = new UserProgress
        {
            UserId = userId,
            ModuleId = moduleId,
            IsUnlocked = true,
            CompletedRequiredProblems = true // sticky flag already stored
        };
        var service = new UserProgressService(
            CreateUnitOfWork(new List<UserProgress> { progress }, null, problems, completions).Object);

        var item = Assert.Single(await service.GetMyProgressAsync(userId));

        Assert.Equal(3, item.RequiredProblemsTotal);
        Assert.Equal(2, item.RequiredProblemsCompleted);
        Assert.True(item.IsUnlocked);
        Assert.True(progress.CompletedRequiredProblems);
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

        // AdminUnlockAsync now also computes required-problem counts for the response.
        var problemRepo = new Mock<IModuleProblemRepository>();
        problemRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ModuleProblem>());
        var completionRepo = new Mock<IUserProblemCompletionRepository>();
        completionRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<UserProblemCompletion>());

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Users).Returns(users.Object);
        unitOfWork.Setup(u => u.Modules).Returns(modules.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(progresses.Object);
        unitOfWork.Setup(u => u.TrackEnrollments).Returns(enrollments.Object);
        unitOfWork.Setup(u => u.ModuleProblems).Returns(problemRepo.Object);
        unitOfWork.Setup(u => u.UserProblemCompletions).Returns(completionRepo.Object);
        return (unitOfWork, users, modules, progresses, enrollments);
    }

    private static User StudentLearner(Guid id) => new()
    {
        Id = id,
        Name = "Learner",
        Email = "learner@test.com",
        PasswordHash = "hash",
        Role = UserRole.Student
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
            UserId = _learnerId,
            ModuleId = _moduleId,
            IsUnlocked = false,
            PassedExam = true,
            Score = 85,
            CompletedRequiredProblems = true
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
            UserId = _learnerId,
            ModuleId = _moduleId,
            IsUnlocked = true,
            PassedExam = false,
            Score = 40,
            CompletedRequiredProblems = false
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
            Id = _learnerId,
            Name = "Admin",
            Email = "admin@test.com",
            PasswordHash = "hash",
            Role = UserRole.Admin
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
