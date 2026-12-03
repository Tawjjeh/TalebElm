using Moq;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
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
        new(userId, problem.Id, DateTime.UtcNow);

    // `required` required problems; the user has completed the first `completed` of them.
    private static (List<ModuleProblem> Problems, List<UserProblemCompletion> Completions) Scenario(
        Guid userId, Guid moduleId, int required, int completed)
    {
        var problems = Enumerable.Range(0, required).Select(_ => Problem(moduleId)).ToList();
        var completions = problems.Take(completed).Select(p => Completion(userId, p)).ToList();
        return (problems, completions);
    }

    [Fact]
    public async Task GetMyProgressAsync_FiltersByUser()
    {
        var userId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var rows = new List<UserProgress>
        {
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = false, Score = 0 },
            new() { UserId = otherId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = true, Score = 10 }
        };
        var unitOfWork = CreateUnitOfWork(rows);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetMyProgressAsync(userId);

        Assert.Single(result);
        Assert.Equal(rows[0].ModuleId, result[0].ModuleId);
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
        repository.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult<IReadOnlyList<UserProgress>>(new List<UserProgress>());
            });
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
}
