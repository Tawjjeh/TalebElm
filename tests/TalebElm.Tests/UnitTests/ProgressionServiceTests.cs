using Moq;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class ProgressionServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _trackId = Guid.NewGuid();

    private readonly Module _current;
    private readonly Module _next;
    private readonly UserProgress _currentProgress;

    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IModuleRepository> _modules = new();
    private readonly Mock<IUserProgressRepository> _progresses = new();
    private readonly Mock<IExamRepository> _exams = new();
    private readonly Mock<IModuleProblemRepository> _problems = new();
    private readonly Mock<IUserProblemCompletionRepository> _completions = new();

    public ProgressionServiceTests()
    {
        _current = new Module { Id = Guid.NewGuid(), TrackId = _trackId, Order = 1 };
        _next = new Module { Id = Guid.NewGuid(), TrackId = _trackId, Order = 2 };
        _currentProgress = new UserProgress
        {
            UserId = _userId,
            ModuleId = _current.Id,
            TrackId = _trackId,
            IsUnlocked = true
        };

        _uow.Setup(u => u.Modules).Returns(_modules.Object);
        _uow.Setup(u => u.UserProgresses).Returns(_progresses.Object);
        _uow.Setup(u => u.Exams).Returns(_exams.Object);
        _uow.Setup(u => u.ModuleProblems).Returns(_problems.Object);
        _uow.Setup(u => u.UserProblemCompletions).Returns(_completions.Object);

        _modules.Setup(m => m.GetByIdAsync(_current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_current);
        _modules.Setup(m => m.GetNextModuleAsync(_trackId, _current.Order, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_next);

        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_currentProgress);
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _next.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserProgress?)null);

        // Default scenario: no exam, no required problems.
        SetExam(false);
        SetRequired(0, completed: 0);
    }

    // ---- helpers -------------------------------------------------------

    private ProgressionService CreateService() => new(_uow.Object);

    private void SetExam(bool exists)
        => _exams.Setup(e => e.GetByModuleIdAsync(_current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(exists ? new Exam { ModuleId = _current.Id } : null);

    private void SetRequired(int required, int completed)
    {
        _problems.Setup(p => p.CountRequiredAsync(_current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(required);
        _completions.Setup(c => c.CountRequiredCompletedAsync(_userId, _current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(completed);
    }

    private Task<bool> RunAsync() => CreateService().TryUnlockNextModuleAsync(_userId, _current.Id);

    private void VerifyNextWasCreatedUnlocked()
        => _progresses.Verify(p => p.AddAsync(
            It.Is<UserProgress>(x => x.UserId == _userId && x.ModuleId == _next.Id && x.IsUnlocked),
            It.IsAny<CancellationToken>()), Times.Once);

    private void VerifyNothingWasCreated()
        => _progresses.Verify(p => p.AddAsync(It.IsAny<UserProgress>(), It.IsAny<CancellationToken>()), Times.Never);

    // ---- gate combinations ---------------------------------------------

    [Fact]
    public async Task ModuleWithNeitherExamNorRequiredProblems_DoesNotUnlock()
    {
        var result = await RunAsync();

        Assert.False(result);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task ExamOnly_Passed_Unlocks()
    {
        SetExam(true);
        _currentProgress.PassedExam = true;

        var result = await RunAsync();

        Assert.True(result);
        VerifyNextWasCreatedUnlocked();
    }

    [Fact]
    public async Task ExamOnly_NotPassed_DoesNotUnlock()
    {
        SetExam(true);

        var result = await RunAsync();

        Assert.False(result);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task ProblemsOnly_AllCompleted_RaisesFlagAndUnlocks()
    {
        SetRequired(required: 2, completed: 2);

        var result = await RunAsync();

        Assert.True(_currentProgress.CompletedRequiredProblems);
        Assert.True(result);
        VerifyNextWasCreatedUnlocked();
    }

    [Fact]
    public async Task ProblemsOnly_PartiallyCompleted_KeepsFlagFalseAndDoesNotUnlock()
    {
        SetRequired(required: 3, completed: 2);

        var result = await RunAsync();

        Assert.False(_currentProgress.CompletedRequiredProblems);
        Assert.False(result);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task Both_ExamPassedAndProblemsComplete_Unlocks()
    {
        SetExam(true);
        SetRequired(required: 2, completed: 2);
        _currentProgress.PassedExam = true;

        var result = await RunAsync();

        Assert.True(result);
        VerifyNextWasCreatedUnlocked();
    }

    [Fact]
    public async Task Both_ExamPassedButProblemsIncomplete_DoesNotUnlock()
    {
        SetExam(true);
        SetRequired(required: 2, completed: 1);
        _currentProgress.PassedExam = true;

        var result = await RunAsync();

        Assert.False(result);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task Both_ProblemsCompleteButExamNotPassed_RaisesFlagButDoesNotUnlock()
    {
        SetExam(true);
        SetRequired(required: 2, completed: 2);

        var result = await RunAsync();

        // The flag is raised in memory even though nothing unlocks: the caller must save.
        Assert.True(_currentProgress.CompletedRequiredProblems);
        Assert.False(result);
        VerifyNothingWasCreated();
    }

    // ---- last module, idempotency, gaps, sticky ------------------------

    [Fact]
    public async Task LastModule_AllGatesMet_ReturnsFalseWithoutThrowing()
    {
        SetExam(true);
        _currentProgress.PassedExam = true;
        _modules.Setup(m => m.GetNextModuleAsync(_trackId, _current.Order, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Module?)null);

        var result = await RunAsync();

        Assert.False(result);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task NextModuleAlreadyUnlocked_ReturnsFalseAndCreatesNothing()
    {
        SetExam(true);
        _currentProgress.PassedExam = true;
        var existing = new UserProgress { UserId = _userId, ModuleId = _next.Id, TrackId = _trackId, IsUnlocked = true };
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _next.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await RunAsync();

        Assert.False(result);
        Assert.True(existing.IsUnlocked);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task NextModuleHasLockedProgressRow_UnlocksItInPlace()
    {
        SetExam(true);
        _currentProgress.PassedExam = true;
        var existing = new UserProgress { UserId = _userId, ModuleId = _next.Id, TrackId = _trackId, IsUnlocked = false };
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _next.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await RunAsync();

        Assert.True(result);
        Assert.True(existing.IsUnlocked);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task CalledTwice_SecondCallDoesNotCreateAnotherRow()
    {
        SetExam(true);
        _currentProgress.PassedExam = true;
        UserProgress? created = null;
        _progresses.Setup(p => p.AddAsync(It.IsAny<UserProgress>(), It.IsAny<CancellationToken>()))
            .Callback<UserProgress, CancellationToken>((row, _) => created = row)
            .Returns(Task.CompletedTask);

        var first = await RunAsync();

        // After the first call the row exists, as it would once the caller saved.
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _next.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(created);

        var second = await RunAsync();

        Assert.True(first);
        Assert.False(second);
        _progresses.Verify(p => p.AddAsync(It.IsAny<UserProgress>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ModuleOrderGaps_UnlocksTheNextHigherOrder()
    {
        // The repository returns the lowest greater Order (here 7, not 2): the service must use it as is.
        var gapNext = new Module { Id = Guid.NewGuid(), TrackId = _trackId, Order = 7 };
        SetExam(true);
        _currentProgress.PassedExam = true;
        _modules.Setup(m => m.GetNextModuleAsync(_trackId, _current.Order, It.IsAny<CancellationToken>()))
            .ReturnsAsync(gapNext);
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, gapNext.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserProgress?)null);

        var result = await RunAsync();

        Assert.True(result);
        _progresses.Verify(p => p.AddAsync(
            It.Is<UserProgress>(x => x.ModuleId == gapNext.Id && x.IsUnlocked),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RequiredProblemAddedAfterUnlock_FlagStaysTrueAndNothingIsRelocked()
    {
        // Learner already finished everything and the flag is sticky-true...
        SetExam(true);
        _currentProgress.PassedExam = true;
        _currentProgress.CompletedRequiredProblems = true;
        // ...then an admin adds a 3rd required problem the learner has not solved.
        SetRequired(required: 3, completed: 2);
        var alreadyUnlocked = new UserProgress { UserId = _userId, ModuleId = _next.Id, TrackId = _trackId, IsUnlocked = true };
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _next.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(alreadyUnlocked);

        var result = await RunAsync();

        Assert.True(_currentProgress.CompletedRequiredProblems);
        Assert.True(_currentProgress.PassedExam);
        Assert.True(alreadyUnlocked.IsUnlocked);
        Assert.False(result);
        // The sticky flag short-circuits the recount entirely.
        _completions.Verify(c => c.CountRequiredCompletedAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LockedCurrentProgress_ThrowsForbiddenAndDoesNotUnlockNext()
    {
        SetExam(true);
        _currentProgress.IsUnlocked = false;
        _currentProgress.PassedExam = true;

        await Assert.ThrowsAsync<ForbiddenException>(RunAsync);
        VerifyNothingWasCreated();
    }

    [Fact]
    public async Task MissingModule_ThrowsNotFound()
    {
        var missing = Guid.NewGuid();
        _modules.Setup(m => m.GetByIdAsync(missing, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Module?)null);

        await Assert.ThrowsAsync<NotFoundException>(
            () => CreateService().TryUnlockNextModuleAsync(_userId, missing));
    }

    [Fact]
    public async Task MissingProgressRow_ThrowsNotFound()
    {
        _progresses.Setup(p => p.GetByUserAndModuleAsync(_userId, _current.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserProgress?)null);

        await Assert.ThrowsAsync<NotFoundException>(RunAsync);
    }
}
