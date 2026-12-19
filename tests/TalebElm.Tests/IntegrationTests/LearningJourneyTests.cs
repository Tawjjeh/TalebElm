using Microsoft.EntityFrameworkCore;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.IntegrationTests;

public sealed class LearningJourneyTests : SqliteTestBase
{
    [Fact]
    public async Task FullLearningJourney_UnlocksNextModule_OnlyAfterExamAndRequiredProblem_AndKeepsLearnerBIsolated()
    {
        var seed = await SeedAsync();

        var unitOfWork = new UnitOfWork(DbContext);
        var progression = new ProgressionService(unitOfWork);
        var examService = new ExamService(unitOfWork, new CreateExamRequestValidator(), new UpdateExamRequestValidator(), new UpdateExamQuestionRequestValidator(), new AddExamOptionRequestValidator(), progression);
        var enrollmentService = new TrackEnrollmentService(unitOfWork);

        await enrollmentService.EnrollAsync(seed.LearnerA.Id, seed.Track.Id);
        await enrollmentService.EnrollAsync(seed.LearnerB.Id, seed.Track.Id);
        ClearTracker();

        AssertFirstModuleOnly(await GetProgressRowsAsync(seed.LearnerA.Id), seed.LearnerA.Id, seed.Module1.Id);
        AssertFirstModuleOnly(await GetProgressRowsAsync(seed.LearnerB.Id), seed.LearnerB.Id, seed.Module1.Id);

        var failedAttempt = await SubmitAsync(
            examService,
            seed.LearnerA.Id,
            seed.Exam.Id,
            seed.Question.Id,
            seed.WrongOption.Id);

        Assert.False(failedAttempt.Passed);
        Assert.Equal(0, failedAttempt.Score);

        var learnerAModule1 = await GetProgressAsync(seed.LearnerA.Id, seed.Module1.Id);
        Assert.Equal(0, learnerAModule1.Score);
        Assert.False(learnerAModule1.PassedExam);
        Assert.Equal(0, await CountProgressAsync(seed.LearnerA.Id, seed.Module2.Id));

        var passedAttempt = await SubmitAsync(
            examService,
            seed.LearnerA.Id,
            seed.Exam.Id,
            seed.Question.Id,
            seed.CorrectOption.Id);

        Assert.True(passedAttempt.Passed);
        Assert.Equal(100, passedAttempt.Score);

        learnerAModule1 = await GetProgressAsync(seed.LearnerA.Id, seed.Module1.Id);
        Assert.True(learnerAModule1.PassedExam);
        Assert.False(learnerAModule1.CompletedRequiredProblems);
        Assert.Equal(0, await CountProgressAsync(seed.LearnerA.Id, seed.Module2.Id));

        DbContext.UserProblemCompletions.Add(new UserProblemCompletion(
            seed.LearnerA.Id,
            seed.RequiredProblem,
            DateTime.UtcNow,
            externalSubmissionId: "submission-1"));
        await SaveChangesAsync();
        ClearTracker();

        var unlocked = await progression.TryUnlockNextModuleAsync(seed.LearnerA.Id, seed.Module1.Id);
        Assert.True(unlocked);
        await unitOfWork.SaveChangesAsync();

        var progressAfterProblem = await GetProgressRowsAsync(seed.LearnerA.Id);
        Assert.Equal(2, progressAfterProblem.Count);

        var module1AfterProblem = Assert.Single(progressAfterProblem, p => p.ModuleId == seed.Module1.Id);
        Assert.True(module1AfterProblem.CompletedRequiredProblems);

        var module2AfterProblem = Assert.Single(progressAfterProblem, p => p.ModuleId == seed.Module2.Id);
        Assert.True(module2AfterProblem.IsUnlocked);
        Assert.DoesNotContain(progressAfterProblem, p => p.ModuleId == seed.Module3.Id);

        var failedRetake = await SubmitAsync(
            examService,
            seed.LearnerA.Id,
            seed.Exam.Id,
            seed.Question.Id,
            seed.WrongOption.Id);

        Assert.False(failedRetake.Passed);
        Assert.Equal(0, failedRetake.Score);

        var finalProgress = await GetProgressRowsAsync(seed.LearnerA.Id);
        Assert.Equal(2, finalProgress.Count);

        var finalModule1 = Assert.Single(finalProgress, p => p.ModuleId == seed.Module1.Id);
        Assert.Equal(0, finalModule1.Score);
        Assert.True(finalModule1.PassedExam);
        Assert.True(finalModule1.CompletedRequiredProblems);

        var finalModule2 = Assert.Single(finalProgress, p => p.ModuleId == seed.Module2.Id);
        Assert.True(finalModule2.IsUnlocked);
        Assert.DoesNotContain(finalProgress, p => p.ModuleId == seed.Module3.Id);

        AssertFirstModuleOnly(await GetProgressRowsAsync(seed.LearnerB.Id), seed.LearnerB.Id, seed.Module1.Id);
    }

    private async Task<SeedData> SeedAsync()
    {
        var track = new Track
        {
            Name = "Backend",
            Description = "Learning journey track",
            Status = TrackStatus.Published
        };
        var module1 = new Module { TrackId = track.Id, Title = "Module 1", Order = 1 };
        var module2 = new Module { TrackId = track.Id, Title = "Module 2", Order = 2 };
        var module3 = new Module { TrackId = track.Id, Title = "Module 3", Order = 3 };

        DbContext.AddRange(track, module1, module2, module3);
        await SaveChangesAsync();

        var question = new ExamQuestion { Prompt = "2 + 2?", Order = 1, Points = 10 };
        var correctOption = new ExamOption { Text = "4", IsCorrect = true };
        var wrongOption = new ExamOption { Text = "5", IsCorrect = false };
        question.Options.Add(correctOption);
        question.Options.Add(wrongOption);

        var exam = new Exam
        {
            Title = "Module 1 exam",
            PassThreshold = 50,
            ModuleId = module1.Id
        };
        exam.Questions.Add(question);

        var requiredProblem = new ModuleProblem
        {
            ModuleId = module1.Id,
            Title = "Required problem",
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = "158B",
            GitHubTaskId = null,
            Order = 1,
            IsRequired = true
        };
        var learnerA = new User
        {
            Name = "Learner A",
            Email = "learner.a@example.invalid",
            PasswordHash = "test-hash"
        };
        var learnerB = new User
        {
            Name = "Learner B",
            Email = "learner.b@example.invalid",
            PasswordHash = "test-hash"
        };

        DbContext.AddRange(exam, requiredProblem, learnerA, learnerB);
        await SaveChangesAsync();
        ClearTracker();

        return new SeedData(
            track,
            module1,
            module2,
            module3,
            exam,
            question,
            correctOption,
            wrongOption,
            requiredProblem,
            learnerA,
            learnerB);
    }

    private static Task<ExamResultResponse> SubmitAsync(
        ExamService examService,
        Guid userId,
        Guid examId,
        Guid questionId,
        Guid optionId) =>
        examService.SubmitAsync(
            userId,
            new SubmitExamAnswersRequest(examId, [new SubmittedAnswer(questionId, optionId)]));

    private async Task<IReadOnlyList<UserProgress>> GetProgressRowsAsync(Guid userId)
    {
        await using var check = CreateContext();
        return await check.UserProgresses
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .ToListAsync();
    }

    private async Task<UserProgress> GetProgressAsync(Guid userId, Guid moduleId)
    {
        await using var check = CreateContext();
        return await check.UserProgresses
            .AsNoTracking()
            .SingleAsync(p => p.UserId == userId && p.ModuleId == moduleId);
    }

    private async Task<int> CountProgressAsync(Guid userId, Guid moduleId)
    {
        await using var check = CreateContext();
        return await check.UserProgresses
            .AsNoTracking()
            .CountAsync(p => p.UserId == userId && p.ModuleId == moduleId);
    }

    private static void AssertFirstModuleOnly(IReadOnlyList<UserProgress> rows, Guid userId, Guid module1Id)
    {
        var progress = Assert.Single(rows);
        Assert.Equal(userId, progress.UserId);
        Assert.Equal(module1Id, progress.ModuleId);
        Assert.True(progress.IsUnlocked);
        Assert.False(progress.PassedExam);
        Assert.Equal(0, progress.Score);
        Assert.False(progress.CompletedRequiredProblems);
    }

    private sealed record SeedData(
        Track Track,
        Module Module1,
        Module Module2,
        Module Module3,
        Exam Exam,
        ExamQuestion Question,
        ExamOption CorrectOption,
        ExamOption WrongOption,
        ModuleProblem RequiredProblem,
        User LearnerA,
        User LearnerB);
}
