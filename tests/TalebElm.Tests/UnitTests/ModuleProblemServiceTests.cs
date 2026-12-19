using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class ModuleProblemServiceTests
{
    private static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task GetForLearnerAsync_ReturnsProblemsOrderedByOrder()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var problems = new[]
        {
            NewProblem(moduleId, order: 2, title: "Second"),
            NewProblem(moduleId, order: 1, title: "First")
        };
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            Unlocked(moduleId), problems);

        var result = await sut.Service.GetForLearnerAsync(StudentId, moduleId);

        Assert.Equal(new[] { "First", "Second" }, result.Select(p => p.Title));
        Assert.Equal(new[] { 1, 2 }, result.Select(p => p.Order));
        Assert.All(result, p => Assert.NotEqual(Guid.Empty, p.Id));
        sut.Problems.Verify(r => r.GetByModuleAsync(moduleId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetForLearnerAsync_MapsAllLearnerSafeFields()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var problem = NewProblem(moduleId, order: 3, title: "Problem");
        problem.Kind = ProblemKind.GitHubTask;
        problem.ExternalIdentifier = "repo/task";
        problem.Rating = 800;
        problem.IsRequired = false;
        var completion = new UserProblemCompletion(StudentId, problem, DateTime.UtcNow);
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            Unlocked(moduleId), new[] { problem }, new[] { completion });

        var result = await sut.Service.GetForLearnerAsync(StudentId, moduleId);

        var response = Assert.Single(result);
        Assert.Equal(problem.Id, response.Id);
        Assert.Equal("Problem", response.Title);
        Assert.Equal(ProblemKind.GitHubTask, response.Kind);
        Assert.Equal("repo/task", response.ExternalIdentifier);
        Assert.Equal(800, response.Rating);
        Assert.Equal(3, response.Order);
        Assert.False(response.IsRequired);
        Assert.True(response.IsCompleted);
    }

    [Fact]
    public async Task GetForLearnerAsync_WhenModuleHasNoProblems_ReturnsEmptyList()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            Unlocked(moduleId));

        var result = await sut.Service.GetForLearnerAsync(StudentId, moduleId);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetForLearnerAsync_WhenModuleIsMissing_ThrowsNotFound()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, null, PublishedTrack(trackId), Unlocked(moduleId));

        await Assert.ThrowsAsync<NotFoundException>(() => sut.Service.GetForLearnerAsync(StudentId, moduleId));
        sut.Problems.Verify(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetForLearnerAsync_WhenTrackIsMissing_ThrowsNotFound()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), null, Unlocked(moduleId));

        await Assert.ThrowsAsync<NotFoundException>(() => sut.Service.GetForLearnerAsync(StudentId, moduleId));
        sut.Problems.Verify(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(TrackStatus.Draft)]
    [InlineData(TrackStatus.Archived)]
    public async Task GetForLearnerAsync_WhenTrackIsNotPublished_ThrowsNotFound(TrackStatus status)
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId),
            PublishedTrack(trackId, status), Unlocked(moduleId));

        await Assert.ThrowsAsync<NotFoundException>(() => sut.Service.GetForLearnerAsync(StudentId, moduleId));
        sut.Problems.Verify(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetForLearnerAsync_WhenProgressIsMissing_ThrowsForbidden()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId), null);

        await Assert.ThrowsAsync<ForbiddenException>(() => sut.Service.GetForLearnerAsync(StudentId, moduleId));
        sut.Problems.Verify(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetForLearnerAsync_WhenModuleIsLocked_ThrowsForbidden()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            new UserProgress { UserId = StudentId, ModuleId = moduleId, IsUnlocked = false });

        await Assert.ThrowsAsync<ForbiddenException>(() => sut.Service.GetForLearnerAsync(StudentId, moduleId));
        sut.Problems.Verify(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetForLearnerAsync_UsesOnlyCallingLearnersCompletions()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var mine = NewProblem(moduleId, 1, "Mine");
        var theirs = NewProblem(moduleId, 2, "Theirs");
        var completions = new[]
        {
            new UserProblemCompletion(StudentId, mine, DateTime.UtcNow),
            new UserProblemCompletion(OtherUserId, theirs, DateTime.UtcNow)
        };
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            Unlocked(moduleId), new[] { mine, theirs }, completions);

        var result = await sut.Service.GetForLearnerAsync(StudentId, moduleId);

        Assert.True(result.Single(p => p.Id == mine.Id).IsCompleted);
        Assert.False(result.Single(p => p.Id == theirs.Id).IsCompleted);
    }

    [Fact]
    public async Task GetForLearnerAsync_ForwardsCancellationTokenToEveryRepository()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var sut = CreateSut(moduleId, trackId, CreateModule(moduleId, trackId), PublishedTrack(trackId),
            Unlocked(moduleId));
        using var cts = new CancellationTokenSource();

        await sut.Service.GetForLearnerAsync(StudentId, moduleId, cts.Token);

        sut.Modules.Verify(r => r.GetByIdAsync(moduleId, cts.Token), Times.Once);
        sut.Tracks.Verify(r => r.GetByIdAsync(trackId, cts.Token), Times.Once);
        sut.Progresses.Verify(r => r.GetByUserAndModuleAsync(StudentId, moduleId, cts.Token), Times.Once);
        sut.Problems.Verify(r => r.GetByModuleAsync(moduleId, cts.Token), Times.Once);
        sut.Completions.Verify(r => r.GetByUserAndModuleAsync(StudentId, moduleId, cts.Token), Times.Once);
    }

    [Fact]
    public void ModuleProblemResponse_ExposesOnlyLearnerSafeFields()
    {
        var names = typeof(ModuleProblemResponse).GetProperties()
            .Select(p => p.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal(new[]
        {
            "ExternalIdentifier", "Id", "IsCompleted", "IsRequired",
            "Kind", "Order", "Rating", "Title"
        }.OrderBy(name => name), names);
    }

    private static ModuleProblem NewProblem(Guid moduleId, int order, string title)
        => new()
        {
            Id = Guid.NewGuid(),
            ModuleId = moduleId,
            Title = title,
            Kind = ProblemKind.CodeforcesProblem,
            ExternalIdentifier = $"{order}A",
            Rating = 800,
            Order = order,
            IsRequired = true
        };

    private static Module CreateModule(Guid moduleId, Guid trackId)
        => new() { Id = moduleId, TrackId = trackId, Title = "Module", Order = 1 };

    private static Track PublishedTrack(Guid trackId, TrackStatus status = TrackStatus.Published)
        => new()
        {
            Id = trackId,
            Name = "Track",
            Description = "Track",
            Status = status
        };

    private static UserProgress Unlocked(Guid moduleId)
        => new() { UserId = StudentId, ModuleId = moduleId, IsUnlocked = true };

    private static Sut CreateSut(
        Guid moduleId,
        Guid trackId,
        Module? module,
        Track? track,
        UserProgress? progress,
        IReadOnlyList<ModuleProblem>? problems = null,
        IReadOnlyList<UserProblemCompletion>? completions = null)
    {
        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);

        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(track);

        var progresses = new Mock<IUserProgressRepository>();
        progresses.Setup(r => r.GetByUserAndModuleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(progress);

        var problemRepository = new Mock<IModuleProblemRepository>();
        problemRepository.Setup(r => r.GetByModuleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(problems ?? Array.Empty<ModuleProblem>());

        var completionRepository = new Mock<IUserProblemCompletionRepository>();
        completionRepository.Setup(r => r.GetByUserAndModuleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid userId, Guid moduleId, CancellationToken _) =>
                (completions ?? Array.Empty<UserProblemCompletion>())
                    .Where(c => c.UserId == userId && c.ModuleId == moduleId)
                    .ToList());

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.Modules).Returns(modules.Object);
        uow.Setup(u => u.Tracks).Returns(tracks.Object);
        uow.Setup(u => u.UserProgresses).Returns(progresses.Object);
        uow.Setup(u => u.ModuleProblems).Returns(problemRepository.Object);
        uow.Setup(u => u.UserProblemCompletions).Returns(completionRepository.Object);

        return new Sut(
            new ModuleProblemService(uow.Object),
            modules,
            tracks,
            progresses,
            problemRepository,
            completionRepository);
    }

    private sealed record Sut(
        ModuleProblemService Service,
        Mock<IModuleRepository> Modules,
        Mock<ITrackRepository> Tracks,
        Mock<IUserProgressRepository> Progresses,
        Mock<IModuleProblemRepository> Problems,
        Mock<IUserProblemCompletionRepository> Completions);
}
