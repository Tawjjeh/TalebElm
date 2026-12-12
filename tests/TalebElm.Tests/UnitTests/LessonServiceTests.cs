using Moq;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class LessonServiceTests
{
    private static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task GetByModuleAsync_ReturnsLessonsOrderedByOrder()
    {
        var moduleId = Guid.NewGuid();
        var lessons = new List<Lesson>
        {
            new() { Id = Guid.NewGuid(), Title = "Lesson 2", Content = "Second", Order = 2, ModuleId = moduleId },
            new() { Id = Guid.NewGuid(), Title = "Lesson 1", Content = "First", Order = 1, ModuleId = moduleId }
        };

        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = LessonsReturning(lessons);

        var service = CreateService(modules, lessonRepository, UnlockedProgress(moduleId));
        var result = await service.GetByModuleAsync(moduleId);

        Assert.Equal(new[] { "Lesson 1", "Lesson 2" }, result.Select(lesson => lesson.Title));
        Assert.All(result, lesson => Assert.Equal(moduleId, lesson.ModuleId));
    }

    [Fact]
    public async Task GetByModuleAsync_WhenModuleDoesNotExist_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(null);

        var lessonRepository = new Mock<ILessonRepository>();
        var service = CreateService(modules, lessonRepository);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByModuleAsync(moduleId));
        lessonRepository.Verify(r => r.GetByModuleIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_WhenTrackIsNotPublished_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));

        var lessonRepository = new Mock<ILessonRepository>();
        var service = CreateService(modules, lessonRepository, trackStatus: TrackStatus.Draft);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByModuleAsync(moduleId));
        lessonRepository.Verify(r => r.GetByModuleIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_WhenNoLessonsExist_ReturnsEmptyList()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = LessonsReturning(Array.Empty<Lesson>());

        var service = CreateService(modules, lessonRepository, UnlockedProgress(moduleId));
        var result = await service.GetByModuleAsync(moduleId);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByModuleAsync_WithoutAuthenticatedUser_ThrowsUnauthorized()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = new Mock<ILessonRepository>();
        var progress = new Mock<IUserProgressRepository>();

        var service = CreateService(modules, lessonRepository, progress, user: Anonymous());

        await Assert.ThrowsAsync<UnauthorizedException>(() => service.GetByModuleAsync(moduleId));

        progress.Verify(
            r => r.GetByUserAndModuleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_WhenUserHasNoProgress_ThrowsForbidden()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = new Mock<ILessonRepository>();
        var progress = new Mock<IUserProgressRepository>();

        progress.Setup(r => r.GetByUserAndModuleAsync(StudentId, moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserProgress?)null);

        var service = CreateService(modules, lessonRepository, progress);

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetByModuleAsync(moduleId));
        lessonRepository.Verify(r => r.GetByModuleIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_WhenModuleIsLocked_ThrowsForbidden()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = new Mock<ILessonRepository>();
        var progress = LockedProgress(moduleId);

        var service = CreateService(modules, lessonRepository, progress);

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetByModuleAsync(moduleId));
        lessonRepository.Verify(r => r.GetByModuleIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_ForwardsCancellationToken()
    {
        var moduleId = Guid.NewGuid();
        var modules = ModulesReturning(CreateModule(moduleId));
        var lessonRepository = LessonsReturning(Array.Empty<Lesson>());
        var progress = UnlockedProgress(moduleId);

        using var cts = new CancellationTokenSource();

        var service = CreateService(modules, lessonRepository, progress);
        await service.GetByModuleAsync(moduleId, cts.Token);

        modules.Verify(r => r.GetByIdAsync(moduleId, cts.Token), Times.Once);
        progress.Verify(r => r.GetByUserAndModuleAsync(StudentId, moduleId, cts.Token), Times.Once);
        lessonRepository.Verify(r => r.GetByModuleIdAsync(moduleId, cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_WhenLessonExists_ReturnsDetailWithOrderedResources()
    {
        var lessonId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var lesson = new Lesson
        {
            Id = lessonId,
            Title = "C# Basics",
            Content = "Introduction to C#",
            Order = 3,
            ModuleId = moduleId
        };

        var resourceOneId = Guid.NewGuid();
        var resourceTwoId = Guid.NewGuid();
        var resources = new List<LessonResource>
        {
            new() { Id = Guid.NewGuid(), ResourceId = resourceOneId, Order = 2, LessonId = lessonId, Resource = new Resource { Id = resourceOneId, Title = "Video", Kind = ResourceKind.Video, Url = "https://example.com/video" } },
            new() { Id = Guid.NewGuid(), ResourceId = resourceTwoId, Order = 1, LessonId = lessonId, Resource = new Resource { Id = resourceTwoId, Title = "Docs", Kind = ResourceKind.Documentation, Citation = "C# spec" } }
        };

        var modules = ModulesReturning(CreateModule(moduleId));
        var lessons = LessonsByIdReturning(lesson);
        var lessonResources = ResourcesReturning(resources);

        var service = CreateService(
            modules,
            lessons,
            UnlockedProgress(moduleId),
            lessonResources);

        var result = await service.GetByIdAsync(lessonId);

        Assert.Equal(lessonId, result.Id);
        Assert.Equal(moduleId, result.ModuleId);
        Assert.Equal("C# Basics", result.Title);
        Assert.Equal("Introduction to C#", result.Content);
        Assert.Equal(3, result.Order);
        Assert.Equal(new[] { "Docs", "Video" }, result.Resources.Select(resource => resource.Title));
        Assert.Equal(LessonResourceKind.Documentation, result.Resources[0].Kind);
        Assert.Equal("C# spec", result.Resources[0].Citation);
        Assert.Equal(LessonResourceKind.Video, result.Resources[1].Kind);
        Assert.Equal("https://example.com/video", result.Resources[1].Url);
    }

    [Theory]
    [InlineData(ResourceKind.Book, LessonResourceKind.Book)]
    [InlineData(ResourceKind.Documentation, LessonResourceKind.Documentation)]
    [InlineData(ResourceKind.Video, LessonResourceKind.Video)]
    [InlineData(ResourceKind.Article, LessonResourceKind.Article)]
    [InlineData(ResourceKind.Repository, LessonResourceKind.Repository)]
    [InlineData(ResourceKind.Course, LessonResourceKind.Other)]
    [InlineData(ResourceKind.Other, LessonResourceKind.Other)]
    public async Task GetByIdAsync_MapsResourceKindToTheLessonResourceKindContract(
        ResourceKind kind, LessonResourceKind expected)
    {
        var moduleId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var lesson = new Lesson
        {
            Id = lessonId,
            Title = "Lesson",
            Content = "Content",
            Order = 1,
            ModuleId = moduleId
        };
        var resourceId = Guid.NewGuid();
        var resources = new List<LessonResource>
        {
            new()
            {
                Id = Guid.NewGuid(),
                LessonId = lessonId,
                ResourceId = resourceId,
                Order = 1,
                Resource = new Resource
                {
                    Id = resourceId,
                    Title = "Resource",
                    Kind = kind,
                    Language = "en"
                }
            }
        };

        var service = CreateService(
            ModulesReturning(CreateModule(moduleId)),
            LessonsByIdReturning(lesson),
            UnlockedProgress(moduleId),
            ResourcesReturning(resources));

        var result = await service.GetByIdAsync(lessonId);

        Assert.Equal(expected, Assert.Single(result.Resources).Kind);
    }

    [Fact]
    public async Task GetByIdAsync_WhenLessonDoesNotExist_ThrowsNotFoundException()
    {
        var lessonId = Guid.NewGuid();
        var lessons = LessonsByIdReturning(null);

        var lessonResources = new Mock<ILessonResourceRepository>();
        var service = CreateService(new Mock<IModuleRepository>(), lessons, lessonResources: lessonResources);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(lessonId));
        lessonResources.Verify(r => r.GetByLessonIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WhenLessonIsInDraftTrack_ThrowsNotFoundException()
    {
        var lessonId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var lessons = LessonsByIdReturning(new Lesson
        {
            Id = lessonId,
            ModuleId = moduleId
        });

        var lessonResources = new Mock<ILessonResourceRepository>();
        var service = CreateService(
            ModulesReturning(CreateModule(moduleId)),
            lessons,
            lessonResources: lessonResources,
            trackStatus: TrackStatus.Draft);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(lessonId));
        lessonResources.Verify(r => r.GetByLessonIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WhenModuleIsMissing_ThrowsNotFoundException()
    {
        var lessonId = Guid.NewGuid();
        var lessons = LessonsByIdReturning(new Lesson { Id = lessonId, ModuleId = Guid.NewGuid() });

        var lessonResources = new Mock<ILessonResourceRepository>();
        var service = CreateService(ModulesReturning(null), lessons, lessonResources: lessonResources);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(lessonId));
        lessonResources.Verify(r => r.GetByLessonIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WithoutAuthenticatedUser_ThrowsUnauthorized()
    {
        var lessonId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var lessons = LessonsByIdReturning(new Lesson { Id = lessonId, ModuleId = moduleId });

        var progress = new Mock<IUserProgressRepository>();
        var service = CreateService(
            ModulesReturning(CreateModule(moduleId)),
            lessons,
            progress,
            user: Anonymous());

        await Assert.ThrowsAsync<UnauthorizedException>(() => service.GetByIdAsync(lessonId));
        progress.Verify(
            r => r.GetByUserAndModuleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WhenModuleIsLocked_ThrowsForbidden()
    {
        var lessonId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();
        var lessons = LessonsByIdReturning(new Lesson { Id = lessonId, ModuleId = moduleId });

        var lessonResources = new Mock<ILessonResourceRepository>();
        var service = CreateService(
            ModulesReturning(CreateModule(moduleId)),
            lessons,
            LockedProgress(moduleId),
            lessonResources);

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetByIdAsync(lessonId));
        lessonResources.Verify(r => r.GetByLessonIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static LessonService CreateService(
        Mock<IModuleRepository> modules,
        Mock<ILessonRepository> lessons,
        Mock<IUserProgressRepository>? progresses = null,
        Mock<ILessonResourceRepository>? lessonResources = null,
        ICurrentUserService? user = null,
        TrackStatus trackStatus = TrackStatus.Published)
        => new(CreateUnitOfWork(modules, lessons, progresses, lessonResources, trackStatus).Object,
            user ?? SignedInAs(StudentId),
            new CreateLessonRequestValidator(),
            new UpdateLessonRequestValidator());

    private static Mock<IUnitOfWork> CreateUnitOfWork(
        Mock<IModuleRepository> modules,
        Mock<ILessonRepository> lessons,
        Mock<IUserProgressRepository>? progresses = null,
        Mock<ILessonResourceRepository>? lessonResources = null,
        TrackStatus trackStatus = TrackStatus.Published)
    {
        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => new Track
            {
                Id = id,
                Name = "Track",
                Description = "Track",
                Status = trackStatus
            });

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Modules).Returns(modules.Object);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns((progresses ?? new Mock<IUserProgressRepository>()).Object);
        unitOfWork.Setup(u => u.LessonResources).Returns((lessonResources ?? new Mock<ILessonResourceRepository>()).Object);
        return unitOfWork;
    }

    private static Mock<IModuleRepository> ModulesReturning(Module? module)
    {
        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        return modules;
    }

    private static Mock<ILessonRepository> LessonsReturning(IReadOnlyList<Lesson> lessons)
    {
        var repository = new Mock<ILessonRepository>();
        repository.Setup(r => r.GetByModuleIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lessons);
        return repository;
    }

    private static Mock<ILessonRepository> LessonsByIdReturning(Lesson? lesson)
    {
        var repository = new Mock<ILessonRepository>();
        repository.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lesson);
        return repository;
    }

    private static Mock<ILessonResourceRepository> ResourcesReturning(IReadOnlyList<LessonResource> resources)
    {
        var repository = new Mock<ILessonResourceRepository>();
        repository.Setup(r => r.GetByLessonIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(resources);
        return repository;
    }

    private static Mock<IUserProgressRepository> UnlockedProgress(Guid moduleId)
    {
        var progresses = new Mock<IUserProgressRepository>();
        progresses.Setup(r => r.GetByUserAndModuleAsync(StudentId, moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProgress { UserId = StudentId, ModuleId = moduleId, IsUnlocked = true });
        return progresses;
    }

    private static Mock<IUserProgressRepository> LockedProgress(Guid moduleId)
    {
        var progresses = new Mock<IUserProgressRepository>();
        progresses.Setup(r => r.GetByUserAndModuleAsync(StudentId, moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProgress { UserId = StudentId, ModuleId = moduleId, IsUnlocked = false });
        return progresses;
    }

    private static Module CreateModule(Guid moduleId)
        => new()
        {
            Id = moduleId,
            Title = "Module",
            Summary = "Summary",
            Order = 1,
            TrackId = Guid.NewGuid()
        };

    private static ICurrentUserService SignedInAs(Guid userId) => new TestCurrentUserService(userId.ToString());

    private static ICurrentUserService Anonymous() => new TestCurrentUserService(null);

    private sealed class TestCurrentUserService(string? userId) : ICurrentUserService
    {
        public string? UserId() => userId;
    }
}
