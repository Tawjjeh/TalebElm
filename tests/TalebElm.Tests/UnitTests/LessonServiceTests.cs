using Moq;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class LessonServiceTests
{
    [Fact]
    public async Task GetByModuleAsync_ReturnsLessonsOrderedByOrder()
    {
        var moduleId = Guid.NewGuid();
        var lessons = new List<Lesson>
        {
            new() { Id = Guid.NewGuid(), Title = "Lesson 2", Content = "Second", Order = 2, ModuleId = moduleId },
            new() { Id = Guid.NewGuid(), Title = "Lesson 1", Content = "First", Order = 1, ModuleId = moduleId }
        };

        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(moduleId))
            .ReturnsAsync(new Module { Id = moduleId, Title = "Module", Order = 1, TrackId = Guid.NewGuid() });

        var lessonRepository = new Mock<ILessonRepository>();
        lessonRepository.Setup(r => r.GetByModuleIdAsync(moduleId)).ReturnsAsync(lessons);

        var service = new LessonService(CreateUnitOfWork(modules, lessonRepository).Object);
        var result = await service.GetByModuleAsync(moduleId);

        Assert.Equal(new[] { "Lesson 1", "Lesson 2" }, result.Select(lesson => lesson.Title));
        Assert.All(result, lesson => Assert.Equal(moduleId, lesson.ModuleId));
    }

    [Fact]
    public async Task GetByModuleAsync_WhenModuleDoesNotExist_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(moduleId)).ReturnsAsync((Module?)null);

        var lessonRepository = new Mock<ILessonRepository>();
        var service = new LessonService(CreateUnitOfWork(modules, lessonRepository).Object);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByModuleAsync(moduleId));
        lessonRepository.Verify(r => r.GetByModuleIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetByModuleAsync_WhenNoLessonsExist_ReturnsEmptyList()
    {
        var moduleId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        modules.Setup(r => r.GetByIdAsync(moduleId))
            .ReturnsAsync(new Module { Id = moduleId, Title = "Module", Order = 1, TrackId = Guid.NewGuid() });

        var lessonRepository = new Mock<ILessonRepository>();
        lessonRepository.Setup(r => r.GetByModuleIdAsync(moduleId))
            .ReturnsAsync(Array.Empty<Lesson>());

        var service = new LessonService(CreateUnitOfWork(modules, lessonRepository).Object);
        var result = await service.GetByModuleAsync(moduleId);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByModuleAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();

        var ct = cts.Token;
        var moduleId = Guid.NewGuid();

        var modules = new Mock<IModuleRepository>();

        modules.Setup(r => r.GetByIdAsync(moduleId, ct))
            .ReturnsAsync(new Module { Id = moduleId, Title = "Module", Order = 1, TrackId = Guid.NewGuid() });

        var lessonRepository = new Mock<ILessonRepository>();

        lessonRepository.Setup(r => r.GetByModuleIdAsync(moduleId, ct))
            .ReturnsAsync(new List<Lesson>());

        var service = new LessonService(CreateUnitOfWork(modules, lessonRepository).Object);

        var result = await service.GetByModuleAsync(moduleId, ct);

        Assert.Empty(result);

        modules.Verify(
            r => r.GetByIdAsync(moduleId, ct),
            Times.Once);

        lessonRepository.Verify(
            r => r.GetByModuleIdAsync(moduleId, ct),
            Times.Once);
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
            new() { Id = Guid.NewGuid(), ResourceId = resourceOneId, Order = 2, LessonId = lessonId, Resource = new Resource { Id = Guid.NewGuid(), Title = "Video", Kind = ResourceKind.Video, Url = "https://example.com/video" } },
            new() { Id = Guid.NewGuid(), ResourceId = resourceTwoId, Order = 1, LessonId = lessonId, Resource = new Resource { Id = Guid.NewGuid(), Title = "Docs", Kind = ResourceKind.Documentation, Citation = "C# spec" } }
        };

        var lessons = new Mock<ILessonRepository>();
        lessons.Setup(r => r.GetByIdAsync(lessonId)).ReturnsAsync(lesson);

        var lessonResources = new Mock<ILessonResourceRepository>();
        lessonResources.Setup(r => r.GetByLessonIdAsync(lessonId)).ReturnsAsync(resources);

        var service = new LessonService(CreateUnitOfWork(
            new Mock<IModuleRepository>(),
            lessons,
            lessonResources).Object);

        var result = await service.GetByIdAsync(lessonId);

        Assert.Equal(lessonId, result.Id);
        Assert.Equal(moduleId, result.ModuleId);
        Assert.Equal("C# Basics", result.Title);
        Assert.Equal("Introduction to C#", result.Content);
        Assert.Equal(3, result.Order);
        Assert.Equal(new[] { "Docs", "Video" }, result.Resources.Select(resource => resource.Title));
        Assert.Equal(ResourceKind.Documentation, result.Resources[0].Kind);
        Assert.Equal("C# spec", result.Resources[0].Citation);
        Assert.Equal(ResourceKind.Video, result.Resources[1].Kind);
        Assert.Equal("https://example.com/video", result.Resources[1].Url);
    }

    [Fact]
    public async Task GetByIdAsync_WhenLessonDoesNotExist_ThrowsNotFoundException()
    {
        var lessonId = Guid.NewGuid();
        var lessons = new Mock<ILessonRepository>();
        lessons.Setup(r => r.GetByIdAsync(lessonId)).ReturnsAsync((Lesson?)null);

        var lessonResources = new Mock<ILessonResourceRepository>();
        var service = new LessonService(CreateUnitOfWork(
            new Mock<IModuleRepository>(),
            lessons,
            lessonResources).Object);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(lessonId));
        lessonResources.Verify(r => r.GetByLessonIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();

        var ct = cts.Token;
        var lessonId = Guid.NewGuid();
        var moduleId = Guid.NewGuid();

        var lessons = new Mock<ILessonRepository>();

        lessons.Setup(r => r.GetByIdAsync(lessonId, ct))
            .ReturnsAsync(new Lesson
            {
                Id = lessonId,
                Title = "C# Basics",
                Content = "Introduction to C#",
                Order = 3,
                ModuleId = moduleId
            });

        var lessonResources = new Mock<ILessonResourceRepository>();

        lessonResources.Setup(r => r.GetByLessonIdAsync(lessonId, ct))
            .ReturnsAsync(new List<LessonResource>());

        var service = new LessonService(CreateUnitOfWork(
            new Mock<IModuleRepository>(),
            lessons,
            lessonResources).Object);

        var result = await service.GetByIdAsync(lessonId, ct);

        Assert.Equal(lessonId, result.Id);

        lessons.Verify(
            r => r.GetByIdAsync(lessonId, ct),
            Times.Once);

        lessonResources.Verify(
            r => r.GetByLessonIdAsync(lessonId, ct),
            Times.Once);
    }

    private static Mock<IUnitOfWork> CreateUnitOfWork(
        Mock<IModuleRepository> modules,
        Mock<ILessonRepository> lessons,
        Mock<ILessonResourceRepository>? lessonResources = null)
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Modules).Returns(modules.Object);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);
        unitOfWork.Setup(u => u.LessonResources).Returns((lessonResources ?? new Mock<ILessonResourceRepository>()).Object);
        return unitOfWork;
    }
}
