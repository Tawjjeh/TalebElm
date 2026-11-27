using System.Text.Json;
using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Tests.UnitTests;

public class ExamServiceTests
{
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IExamRepository> _exams = new();
    private readonly Mock<IUserProgressRepository> _progresses = new();
    private readonly Mock<IModuleRepository> _modules = new();
    private readonly Mock<IProgressionService> _progression = new();
    private readonly ExamService _sut;

    private readonly Guid _learnerId = Guid.NewGuid();
    private readonly Exam _exam;
    private readonly Module _module;
    private readonly Module _nextModule;
    private readonly UserProgress _progress = new() { Score = 42, PassedExam = false, IsUnlocked = true };

    public ExamServiceTests()
    {
        // 3 questions x 10 points, 2 options each (1 correct, 1 wrong), passing score 70.
        _exam = new Exam
        {
            Id = Guid.NewGuid(),
            ModuleId = Guid.NewGuid(),
            PassThreshold = 70,
            Questions = Enumerable.Range(0, 3).Select(_ => new ExamQuestion
            {
                Id = Guid.NewGuid(),
                Points = 10,
                Options = new List<ExamOption>
                {
                    new() { Id = Guid.NewGuid(), IsCorrect = true },
                    new() { Id = Guid.NewGuid(), IsCorrect = false }
                }
            }).ToList()
        };

        var trackId = Guid.NewGuid();
        _module = new Module { Id = _exam.ModuleId, TrackId = trackId, Order = 1 };
        _nextModule = new Module { Id = Guid.NewGuid(), TrackId = trackId, Order = 2 };
        _progress.UserId = _learnerId;
        _progress.ModuleId = _module.Id;

        _modules.Setup(r => r.GetByIdAsync(_module.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_module);
        _exams.Setup(r => r.GetWithQuestionsAsync(_exam.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_exam);
        // Simulate EF fixup: adding/removing through the set updates the
        // question's in-memory Options collection.
        _exams.Setup(r => r.AddOptionAsync(It.IsAny<ExamQuestion>(), It.IsAny<ExamOption>(), It.IsAny<CancellationToken>()))
            .Callback<ExamQuestion, ExamOption, CancellationToken>((q, o, _) => q.Options.Add(o))
            .Returns(Task.CompletedTask);
        _exams.Setup(r => r.RemoveOptionAsync(It.IsAny<ExamOption>(), It.IsAny<CancellationToken>()))
            .Callback<ExamOption, CancellationToken>((o, _) =>
            {
                foreach (var q in _exam.Questions)
                    q.Options.Remove(o);
            })
            .Returns(Task.CompletedTask);
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>())).ReturnsAsync(_progress);
        _unitOfWork.SetupGet(u => u.Exams).Returns(_exams.Object);
        _unitOfWork.SetupGet(u => u.UserProgresses).Returns(_progresses.Object);
        _unitOfWork.SetupGet(u => u.Modules).Returns(_modules.Object);

        _sut = new ExamService(
            _unitOfWork.Object,
            new CreateExamRequestValidator(),
            new UpdateExamRequestValidator(),
            new UpdateExamQuestionRequestValidator(),
            new AddExamOptionRequestValidator(),
            _progression.Object);
    }

    [Fact]
    public async Task GetByIdAsync_WhenExamExists_ReturnsExamResponse()
    {
        var exam = new Exam
        {
            Id = Guid.NewGuid(),
            Title = "C# Basics",
            PassThreshold = 60,
            ModuleId = Guid.NewGuid()
        };
        _unitOfWork.Setup(u => u.Exams.GetByIdAsync(exam.Id)).ReturnsAsync(exam);

        var result = await _sut.GetByIdAsync(exam.Id);

        Assert.Equal(exam.Id, result.Id);
        Assert.Equal(exam.Title, result.Title);
        Assert.Equal(exam.PassThreshold, result.PassThreshold);
        Assert.Equal(exam.ModuleId, result.ModuleId);
    }

    [Fact]
    public async Task GetByIdAsync_WhenExamMissing_ThrowsNotFoundException()
    {
        var id = Guid.NewGuid();
        _unitOfWork.Setup(u => u.Exams.GetByIdAsync(id)).ReturnsAsync((Exam?)null);

        var ex = await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(id));

        Assert.Contains(id.ToString(), ex.Message);
    }

    [Fact]
    public async Task GetByIdAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        var examId = Guid.NewGuid();
        var exam = new Exam { Id = examId, Title = "Midterm", PassThreshold = 70, ModuleId = Guid.NewGuid() };

        _exams
            .Setup(r => r.GetByIdAsync(examId, cts.Token))
            .ReturnsAsync(exam);

        var result = await _sut.GetByIdAsync(examId, cts.Token);

        Assert.Equal(examId, result.Id);
        _exams.Verify(r => r.GetByIdAsync(examId, cts.Token), Times.Once);
    }

    #region GetDetailForLearnerAsync_Method_Tests

    // Questions stored out of order; the detail view must order them by Order.
    private Exam DetailExam() => new()
    {
        Id = Guid.NewGuid(),
        Title = "Midterm",
        PassThreshold = 70,
        ModuleId = _exam.ModuleId,
        Questions = new List<ExamQuestion>
        {
            new()
            {
                Id = Guid.NewGuid(), Prompt = "Second", Order = 2, Points = 20,
                Options = new List<ExamOption>
                {
                    new() { Id = Guid.NewGuid(), Text = "B1", IsCorrect = false },
                    new() { Id = Guid.NewGuid(), Text = "B2", IsCorrect = true }
                }
            },
            new()
            {
                Id = Guid.NewGuid(), Prompt = "First", Order = 1, Points = 10,
                Options = new List<ExamOption>
                {
                    new() { Id = Guid.NewGuid(), Text = "A1", IsCorrect = true },
                    new() { Id = Guid.NewGuid(), Text = "A2", IsCorrect = false }
                }
            }
        }
    };

    [Fact]
    public async Task GetDetailForLearnerAsync_WhenUnlocked_ReturnsOrderedQuestionsWithoutAnswerKey()
    {
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetWithQuestionsAsync(detailExam.Id, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);

        var result = await _sut.GetDetailForLearnerAsync(_learnerId, detailExam.Id);

        Assert.Equal(detailExam.Id, result.Id);
        Assert.Equal("Midterm", result.Title);
        Assert.Equal(70, result.PassThreshold);
        Assert.Equal(_exam.ModuleId, result.ModuleId);
        Assert.Equal(new[] { "First", "Second" }, result.Questions.Select(q => q.Prompt));
        Assert.Equal(new[] { 10, 20 }, result.Questions.Select(q => q.Points));
        Assert.Equal(new[] { "A1", "A2" }, result.Questions[0].Options.Select(o => o.Text));
        // The learner DTOs have no IsCorrect member anywhere in their shape.
        Assert.DoesNotContain(typeof(ExamDetailResponse).GetProperties(), p => p.Name == "IsCorrect");
        Assert.DoesNotContain(typeof(ExamQuestionResponse).GetProperties(), p => p.Name == "IsCorrect");
        Assert.DoesNotContain(typeof(ExamOptionResponse).GetProperties(), p => p.Name == "IsCorrect");
    }

    [Fact]
    public async Task GetDetailForLearnerAsync_WhenModuleLocked_ThrowsForbiddenException()
    {
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetWithQuestionsAsync(detailExam.Id, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProgress { UserId = _learnerId, ModuleId = _exam.ModuleId, IsUnlocked = false });

        await Assert.ThrowsAsync<ForbiddenException>(() => _sut.GetDetailForLearnerAsync(_learnerId, detailExam.Id));
    }

    [Fact]
    public async Task GetDetailForLearnerAsync_WhenProgressMissing_ThrowsForbiddenException()
    {
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetWithQuestionsAsync(detailExam.Id, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserProgress?)null);

        await Assert.ThrowsAsync<ForbiddenException>(() => _sut.GetDetailForLearnerAsync(_learnerId, detailExam.Id));
    }

    [Fact]
    public async Task GetDetailForLearnerAsync_WhenExamMissing_ThrowsNotFoundException()
    {
        var examId = Guid.NewGuid();
        _exams.Setup(r => r.GetWithQuestionsAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetDetailForLearnerAsync(_learnerId, examId));
    }

    [Fact]
    public async Task GetDetailForLearnerAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetWithQuestionsAsync(detailExam.Id, cts.Token)).ReturnsAsync(detailExam);

        var result = await _sut.GetDetailForLearnerAsync(_learnerId, detailExam.Id, cts.Token);

        Assert.Equal(detailExam.Id, result.Id);
        _exams.Verify(r => r.GetWithQuestionsAsync(detailExam.Id, cts.Token), Times.Once);
        _progresses.Verify(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetDetailByModuleForLearnerAsync_WhenUnlocked_ReturnsModuleExam()
    {
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetByModuleIdAsync(_exam.ModuleId, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);
        _exams.Setup(r => r.GetWithQuestionsAsync(detailExam.Id, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);

        var result = await _sut.GetDetailByModuleForLearnerAsync(_learnerId, _exam.ModuleId);

        Assert.Equal(detailExam.Id, result.Id);
        Assert.Equal(new[] { "First", "Second" }, result.Questions.Select(q => q.Prompt));
    }

    [Fact]
    public async Task GetDetailByModuleForLearnerAsync_WhenModuleHasNoExam_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        _exams.Setup(r => r.GetByModuleIdAsync(moduleId, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetDetailByModuleForLearnerAsync(_learnerId, moduleId));
    }

    [Fact]
    public async Task GetDetailByModuleForLearnerAsync_WhenModuleLocked_ThrowsForbiddenException()
    {
        var detailExam = DetailExam();
        _exams.Setup(r => r.GetByModuleIdAsync(_exam.ModuleId, It.IsAny<CancellationToken>())).ReturnsAsync(detailExam);
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProgress { UserId = _learnerId, ModuleId = _exam.ModuleId, IsUnlocked = false });

        await Assert.ThrowsAsync<ForbiddenException>(() => _sut.GetDetailByModuleForLearnerAsync(_learnerId, _exam.ModuleId));
    }

    [Fact]
    public async Task Submit_WhenModuleLocked_ThrowsForbiddenExceptionAndSavesNothing()
    {
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProgress { UserId = _learnerId, ModuleId = _exam.ModuleId, IsUnlocked = false });

        await Assert.ThrowsAsync<ForbiddenException>(() => Submit(Answers(true, true, true)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(42, _progress.Score);
    }
    #endregion

    #region CreateAsync_Method_Tests

    private CreateExamRequest ValidCreateRequest(Guid moduleId) => new(
        moduleId, "Final Exam", 60,
        new List<CreateExamQuestionRequest>
        {
            new("What is 2 + 2?", 1, 10, new List<CreateExamOptionRequest>
            {
                new("4", true),
                new("5", false)
            })
        });

    [Fact]
    public async Task CreateAsync_WhenValid_PersistsExamWithQuestionsAndOptions()
    {
        var moduleId = Guid.NewGuid();
        _modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Module { Id = moduleId });
        _exams.Setup(r => r.GetByModuleIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Exam?)null);

        var result = await _sut.CreateAsync(ValidCreateRequest(moduleId));

        Assert.Equal("Final Exam", result.Title);
        Assert.Equal(60, result.PassThreshold);
        Assert.Equal(moduleId, result.ModuleId);
        Assert.NotEqual(Guid.Empty, result.Id);
        _exams.Verify(r => r.AddAsync(It.Is<Exam>(e =>
            e.Title == "Final Exam" && e.ModuleId == moduleId
            && e.Questions.Count == 1
            && e.Questions.Single().Prompt == "What is 2 + 2?"
            && e.Questions.Single().Points == 10
            && e.Questions.Single().Options.Count == 2
            && e.Questions.Single().Options.Count(o => o.IsCorrect) == 1),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenModuleMissing_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        _modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Module?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateAsync(ValidCreateRequest(moduleId)));
        _exams.Verify(r => r.AddAsync(It.IsAny<Exam>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenModuleAlreadyHasExam_ThrowsConflictException()
    {
        var moduleId = Guid.NewGuid();
        _modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Module { Id = moduleId });
        _exams.Setup(r => r.GetByModuleIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Exam { Id = Guid.NewGuid(), ModuleId = moduleId });

        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateAsync(ValidCreateRequest(moduleId)));
        _exams.Verify(r => r.AddAsync(It.IsAny<Exam>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task CreateAsync_WhenCorrectOptionCountIsNotOne_ThrowsFluentValidationException(int correctCount)
    {
        var moduleId = Guid.NewGuid();
        var options = Enumerable.Range(0, 2)
            .Select(i => new CreateExamOptionRequest($"Option {i}", i < correctCount))
            .ToList();
        var request = new CreateExamRequest(moduleId, "Final Exam", 60,
            new List<CreateExamQuestionRequest> { new("Q", 1, 10, options) });

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() => _sut.CreateAsync(request));
        _exams.Verify(r => r.AddAsync(It.IsAny<Exam>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ReturnsLearnerSafeResponseWithoutIsCorrect()
    {
        var moduleId = Guid.NewGuid();
        _modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Module { Id = moduleId });
        _exams.Setup(r => r.GetByModuleIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Exam?)null);

        var result = await _sut.CreateAsync(ValidCreateRequest(moduleId));

        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("IsCorrect", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var moduleId = Guid.NewGuid();
        _modules.Setup(r => r.GetByIdAsync(moduleId, cts.Token)).ReturnsAsync(new Module { Id = moduleId });
        _exams.Setup(r => r.GetByModuleIdAsync(moduleId, cts.Token)).ReturnsAsync((Exam?)null);

        var result = await _sut.CreateAsync(ValidCreateRequest(moduleId), cts.Token);

        Assert.Equal(moduleId, result.ModuleId);
        _modules.Verify(r => r.GetByIdAsync(moduleId, cts.Token), Times.Once);
        _exams.Verify(r => r.GetByModuleIdAsync(moduleId, cts.Token), Times.Once);
    }
    #endregion

    #region UpdateAsync_Method_Tests

    [Fact]
    public async Task UpdateAsync_WhenValid_UpdatesTitleAndThreshold()
    {
        var examId = Guid.NewGuid();
        var exam = new Exam { Id = examId, Title = "Old", PassThreshold = 50, ModuleId = Guid.NewGuid() };
        _exams.Setup(r => r.GetByIdAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync(exam);

        var result = await _sut.UpdateAsync(examId, new UpdateExamRequest("New Title", 80));

        Assert.Equal("New Title", result.Title);
        Assert.Equal(80, result.PassThreshold);
        Assert.Equal(examId, result.Id);
        Assert.Equal("New Title", exam.Title);
        Assert.Equal(80, exam.PassThreshold);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_WhenExamMissing_ThrowsNotFoundException()
    {
        var examId = Guid.NewGuid();
        _exams.Setup(r => r.GetByIdAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateAsync(examId, new UpdateExamRequest("T", 60)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("", 60)]
    [InlineData("T", 0)]
    [InlineData("T", 101)]
    public async Task UpdateAsync_WhenRequestInvalid_ThrowsFluentValidationException(string title, int threshold)
    {
        var examId = Guid.NewGuid();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.UpdateAsync(examId, new UpdateExamRequest(title, threshold)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
    #endregion

    #region UpdateQuestionAsync_Method_Tests

    [Fact]
    public async Task UpdateQuestionAsync_WhenValid_UpdatesPromptOrderAndPoints()
    {
        var question = _exam.Questions.First();

        var result = await _sut.UpdateQuestionAsync(_exam.Id, question.Id, new UpdateExamQuestionRequest("New prompt", 5, 25));

        Assert.Equal(question.Id, result.Id);
        Assert.Equal("New prompt", result.Prompt);
        Assert.Equal(5, result.Order);
        Assert.Equal(25, result.Points);
        Assert.Equal(2, result.Options.Count);
        Assert.Equal("New prompt", question.Prompt);
        Assert.Equal(5, question.Order);
        Assert.Equal(25, question.Points);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateQuestionAsync_WhenOrderDuplicatesAnotherQuestion_ThrowsFluentValidationException()
    {
        // Fixture questions all have Order 0, so updating one to Order 0 duplicates the others.
        var question = _exam.Questions.First();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.UpdateQuestionAsync(_exam.Id, question.Id, new UpdateExamQuestionRequest("Q", 0, 10)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateQuestionAsync_WhenQuestionMissing_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateQuestionAsync(_exam.Id, Guid.NewGuid(), new UpdateExamQuestionRequest("Q", 1, 10)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateQuestionAsync_WhenExamMissing_ThrowsNotFoundException()
    {
        var examId = Guid.NewGuid();
        _exams.Setup(r => r.GetWithQuestionsAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateQuestionAsync(examId, Guid.NewGuid(), new UpdateExamQuestionRequest("Q", 1, 10)));
    }
    #endregion

    #region AddOptionAsync_Method_Tests

    [Fact]
    public async Task AddOptionAsync_WhenAddingWrongOption_KeepsExactlyOneCorrect()
    {
        var question = _exam.Questions.First();

        var result = await _sut.AddOptionAsync(_exam.Id, question.Id, new AddExamOptionRequest("New wrong", false));

        Assert.Equal(3, result.Options.Count);
        Assert.Equal(3, question.Options.Count);
        Assert.Single(question.Options, o => o.IsCorrect);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddOptionAsync_WhenAddingSecondCorrectOption_ThrowsFluentValidationException()
    {
        var question = _exam.Questions.First();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.AddOptionAsync(_exam.Id, question.Id, new AddExamOptionRequest("Second correct", true)));
        // The option is already added to the in-memory collection; the guard
        // only prevents persisting the invalid state.
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddOptionAsync_WhenQuestionMissing_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.AddOptionAsync(_exam.Id, Guid.NewGuid(), new AddExamOptionRequest("X", false)));
    }
    #endregion

    #region RemoveOptionAsync_Method_Tests

    [Fact]
    public async Task RemoveOptionAsync_WhenQuestionKeepsTwoOptionsAndOneCorrect_RemovesIt()
    {
        var question = new ExamQuestion
        {
            Id = Guid.NewGuid(),
            Prompt = "Q",
            Order = 1,
            Points = 10,
            Options = new List<ExamOption>
            {
                new() { Id = Guid.NewGuid(), Text = "A", IsCorrect = true },
                new() { Id = Guid.NewGuid(), Text = "B", IsCorrect = false },
                new() { Id = Guid.NewGuid(), Text = "C", IsCorrect = false }
            }
        };
        var examId = Guid.NewGuid();
        var exam = new Exam { Id = examId, ModuleId = Guid.NewGuid(), Questions = new List<ExamQuestion> { question } };
        _exams.Setup(r => r.GetWithQuestionsAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync(exam);
        _exams.Setup(r => r.RemoveOptionAsync(It.IsAny<ExamOption>(), It.IsAny<CancellationToken>()))
            .Callback<ExamOption, CancellationToken>((o, _) => question.Options.Remove(o))
            .Returns(Task.CompletedTask);
        var wrongOption = question.Options.First(o => !o.IsCorrect);

        var result = await _sut.RemoveOptionAsync(examId, question.Id, wrongOption.Id);

        Assert.Equal(2, result.Options.Count);
        Assert.Equal(2, question.Options.Count);
        Assert.Single(question.Options, o => o.IsCorrect);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemoveOptionAsync_WhenRemovingCorrectOption_ThrowsFluentValidationException()
    {
        var question = _exam.Questions.First();
        var correctOption = question.Options.First(o => o.IsCorrect);

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.RemoveOptionAsync(_exam.Id, question.Id, correctOption.Id));
        // The option is already removed from the in-memory collection; the
        // guard only prevents persisting the invalid state.
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemoveOptionAsync_WhenOnlyOneOptionWouldRemain_ThrowsFluentValidationException()
    {
        var question = _exam.Questions.First();
        var wrongOption = question.Options.First(o => !o.IsCorrect);

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(
            () => _sut.RemoveOptionAsync(_exam.Id, question.Id, wrongOption.Id));
        // The option is already removed from the in-memory collection; the
        // guard only prevents persisting the invalid state.
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemoveOptionAsync_WhenOptionMissing_ThrowsNotFoundException()
    {
        var question = _exam.Questions.First();

        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.RemoveOptionAsync(_exam.Id, question.Id, Guid.NewGuid()));
    }
    #endregion

    #region DeleteAsync_Method_Tests

    [Fact]
    public async Task DeleteAsync_WhenNoLearnerProgress_RemovesExamAndSaves()
    {
        _progresses.Setup(r => r.ExistsForModuleAsync(_exam.ModuleId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await _sut.DeleteAsync(_exam.Id);

        _exams.Verify(r => r.RemoveAsync(_exam, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_WhenLearnerProgressExists_ThrowsConflictException()
    {
        _progresses.Setup(r => r.ExistsForModuleAsync(_exam.ModuleId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteAsync(_exam.Id));
        _exams.Verify(r => r.RemoveAsync(It.IsAny<Exam>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_WhenExamMissing_ThrowsNotFoundException()
    {
        var examId = Guid.NewGuid();
        _exams.Setup(r => r.GetWithQuestionsAsync(examId, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(examId));
        _exams.Verify(r => r.RemoveAsync(It.IsAny<Exam>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    #endregion

    #region SubmtiAsync_Method_Tests

    #region Helper_Methods
    // One answer per question: true = picks the correct option, false = picks the wrong one.
    private List<SubmittedAnswer> Answers(params bool[] correct) =>
        _exam.Questions.Zip(correct, (q, c) => new SubmittedAnswer(q.Id, q.Options.First(o => o.IsCorrect == c).Id)).ToList();

    private Task<ExamResultResponse> Submit(List<SubmittedAnswer>? answers) =>
        _sut.SubmitAsync(_learnerId, new SubmitExamAnswersRequest(_exam.Id, answers!));

    // A rejected submission must throw, save nothing, and leave progress untouched.
    private async Task AssertRejected(List<SubmittedAnswer>? answers)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Submit(answers));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(42, _progress.Score);
        Assert.False(_progress.PassedExam);
    }
    #endregion

    #region scoring: correct, incorrect, partial

    [Theory]
    [InlineData(new[] { true, true, true }, 100, true)]    // all correct
    [InlineData(new[] { false, false, false }, 0, false)]  // all incorrect
    [InlineData(new[] { true, true, false }, 67, false)]   // partial: 66.67 rounds to 67, below 70
    [InlineData(new[] { true, false, false }, 33, false)]  // partial: 33.33 rounds to 33
    public async Task Submit_ScoresAndSaves(bool[] picks, int expectedScore, bool expectedPassed)
    {
        var result = await Submit(Answers(picks));

        Assert.Equal(_exam.Id, result.ExamId);
        Assert.Equal(expectedScore, result.Score);
        Assert.Equal(expectedPassed, result.Passed);
        Assert.Equal(expectedScore, _progress.Score);
        Assert.Equal(expectedPassed, _progress.PassedExam);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_WeightsScoreByQuestionPoints()
    {
        _exam.Questions.First().Points = 30; // total 50
        var result = await Submit(Answers(true, false, false)); // earns 30 of 50

        Assert.Equal(60, result.Score);
    }
    #endregion

    #region score_and_pass_values

    [Theory]
    //        old score, old passed, picks,                       new score, passed stays
    [InlineData(100, true, new[] { false, false, false }, 0, true)]  // fail after pass: score drops, pass kept
    [InlineData(0, false, new[] { true, true, true }, 100, true)]  // pass after fail: pass set
    [InlineData(90, false, new[] { true, true, false }, 67, false)] // lower retry replaces higher, still not passed
    public async Task Submit_LatestScoreWins_PassIsSticky(
        int oldScore, bool oldPassed, bool[] picks, int newScore, bool expectedPassedExam)
    {
        _progress.Score = oldScore;
        _progress.PassedExam = oldPassed;

        await Submit(Answers(picks));

        Assert.Equal(newScore, _progress.Score);              // latest score, never Math.Max
        Assert.Equal(expectedPassedExam, _progress.PassedExam); // needs |= passed
    }

    [Fact]
    public async Task Submit_FailAfterPass_ResponseReportsThisAttemptOnly()
    {
        _progress.PassedExam = true;

        var result = await Submit(Answers(false, false, false));

        Assert.False(result.Passed); // response = this attempt; stored flag stays true
    }
    #endregion

    #region malformed_submissions

    [Fact]
    public Task Submit_NullAnswers_IsRejected() => AssertRejected(null);

    [Fact]
    public Task Submit_UnknownQuestion_IsRejected()
    {
        var answers = Answers(true, true, true);
        answers[0] = new SubmittedAnswer(Guid.NewGuid(), answers[0].OptionId);
        return AssertRejected(answers);
    }

    [Fact]
    public Task Submit_DuplicateAnswer_IsRejected()
    {
        var answers = Answers(true, true, true);
        answers[1] = answers[0]; // question 0 answered twice, question 1 missing
        return AssertRejected(answers);
    }

    [Fact]
    public Task Submit_MissingAnswer_IsRejected() => AssertRejected(Answers(true, true));

    [Fact]
    public Task Submit_OptionFromAnotherQuestion_IsRejected()
    {
        var answers = Answers(true, true, true);
        answers[0] = new SubmittedAnswer(answers[0].QuestionId, _exam.Questions.ElementAt(1).Options.ElementAt(0).Id);
        return AssertRejected(answers);
    }

    [Fact]
    public Task Submit_NonexistentOption_IsRejected()
    {
        var answers = Answers(true, true, true);
        answers[2] = new SubmittedAnswer(answers[2].QuestionId, Guid.NewGuid());
        return AssertRejected(answers);
    }
    #endregion

    #region not_found

    [Fact]
    public async Task Submit_ExamNotFound_Throws()
    {
        _exams.Setup(r => r.GetWithQuestionsAsync(_exam.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Exam?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => Submit(Answers(true, true, true)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Submit_ProgressNotFound_Throws()
    {
        _progresses.Setup(r => r.GetByUserAndModuleAsync(_learnerId, _exam.ModuleId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync((UserProgress?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => Submit(Answers(true, true, true)));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
    #endregion

    #region Unlock_next_module (delegated to IProgressionService)

    [Fact]
    public async Task Submit_Pass_AsksTheProgressionServiceOnceAndSavesOnce()
    {
        var result = await Submit(Answers(true, true, true));

        Assert.True(result.Passed);
        _progression.Verify(p => p.TryUnlockNextModuleAsync(
            _learnerId, _module.Id, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_Pass_UnlockCheckRunsBeforeTheSingleSave()
    {
        // The check can raise CompletedRequiredProblems even when it unlocks nothing,
        // so it must run before the save or that change would be lost.
        var calls = new List<string>();
        _progression.Setup(p => p.TryUnlockNextModuleAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("unlock"))
            .ReturnsAsync(false);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("save"))
            .ReturnsAsync(1);

        await Submit(Answers(true, true, true));

        Assert.Equal(new[] { "unlock", "save" }, calls);
    }

    [Fact]
    public async Task Submit_Fail_DoesNotAskTheProgressionServiceButStillSavesTheScore()
    {
        var result = await Submit(Answers(false, false, false));

        Assert.False(result.Passed);
        _progression.Verify(p => p.TryUnlockNextModuleAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // The reviewer's retake gap: learner already passed, then fails a retake.
    [Fact]
    public async Task Submit_FailRetryAfterPass_KeepsPassAndDoesNotAskTheProgressionService()
    {
        _progress.PassedExam = true;

        var result = await Submit(Answers(false, false, false));

        Assert.False(result.Passed);
        Assert.Equal(0, _progress.Score);
        Assert.True(_progress.PassedExam);   // sticky pass, Decision 4
        _progression.Verify(p => p.TryUnlockNextModuleAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Submit_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var request = new SubmitExamAnswersRequest(_exam.Id, Answers(true, true, true));

        await _sut.SubmitAsync(_learnerId, request, cts.Token);

        _exams.Verify(r => r.GetWithQuestionsAsync(_exam.Id, cts.Token), Times.Once);
        _progression.Verify(p => p.TryUnlockNextModuleAsync(_learnerId, _module.Id, cts.Token), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    #endregion

    #endregion
}
