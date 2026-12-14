using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class ModuleServiceTests
{
    [Fact]
    public async Task GetByTrackAsync_ReturnsModulesOrderedByOrder()
    {
        var trackId = Guid.NewGuid();

        var modules = new List<Module>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Module 2",
                Summary = "Second",
                Order = 2,
                TrackId = trackId
            },
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Module 1",
                Summary = "First",
                Order = 1,
                TrackId = trackId
            }
        };

        var tracks = new Mock<ITrackRepository>();

        tracks.Setup(r => r.GetByIdAsync(
                trackId, CancellationToken.None))
            .ReturnsAsync(new Track
            {
                Id = trackId,
                Name = "Backend",
                Status = TrackStatus.Published
            });

        var moduleRepository = new Mock<IModuleRepository>();

        moduleRepository.Setup(r => r.GetByTrackIdAsync(
                trackId, CancellationToken.None))
            .ReturnsAsync(modules);

        var service = CreateService(
            CreateUnitOfWork(tracks, moduleRepository).Object);

        var result = await service.GetByTrackAsync(trackId);

        Assert.Equal(
            new[] { "Module 1", "Module 2" },
            result.Select(module => module.Title));

        Assert.Equal(
            new[] { 1, 2 },
            result.Select(module => module.Order));
    }

    [Fact]
    public async Task GetByTrackAsync_WhenTrackDoesNotExist_ThrowsNotFoundException()
    {
        var trackId = Guid.NewGuid();

        var tracks = new Mock<ITrackRepository>();

        tracks.Setup(r => r.GetByIdAsync(
                trackId, CancellationToken.None))
            .ReturnsAsync((Track?)null);

        var moduleRepository = new Mock<IModuleRepository>();

        var service = CreateService(
            CreateUnitOfWork(tracks, moduleRepository).Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByTrackAsync(trackId));

        moduleRepository.Verify(
            r => r.GetByTrackIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_WhenModuleExists_ReturnsModuleResponse()
    {
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();

        var module = new Module
        {
            Id = moduleId,
            Title = "C# Fundamentals",
            Summary = "Introduction to C#",
            Order = 1,
            TrackId = trackId
        };

        var moduleRepository = new Mock<IModuleRepository>();

        moduleRepository.Setup(r => r.GetByIdAsync(
                moduleId, CancellationToken.None))
            .ReturnsAsync(module);

        var service = CreateService(
            CreateUnitOfWork(
                new Mock<ITrackRepository>(),
                moduleRepository).Object);

        var result = await service.GetByIdAsync(moduleId);

        Assert.Equal(moduleId, result.Id);
        Assert.Equal("C# Fundamentals", result.Title);
        Assert.Equal("Introduction to C#", result.Summary);
        Assert.Equal(1, result.Order);
        Assert.Equal(trackId, result.TrackId);
    }

    [Fact]
    public async Task GetByIdAsync_WhenModuleDoesNotExist_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();

        var moduleRepository = new Mock<IModuleRepository>();

        moduleRepository.Setup(r => r.GetByIdAsync(
                moduleId, CancellationToken.None))
            .ReturnsAsync((Module?)null);

        var service = CreateService(
            CreateUnitOfWork(
                new Mock<ITrackRepository>(),
                moduleRepository).Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByIdAsync(moduleId));
    }

    [Fact]
    public async Task GetByTrackAsync_ForwardsCancellationTokenToRepositories()
    {
        using var cts = new CancellationTokenSource();

        var ct = cts.Token;
        var trackId = Guid.NewGuid();

        var tracks = new Mock<ITrackRepository>();

        tracks.Setup(r => r.GetByIdAsync(trackId, ct))
            .ReturnsAsync(new Track
            {
                Id = trackId,
                Name = "Backend",
                Status = TrackStatus.Published
            });

        var moduleRepository = new Mock<IModuleRepository>();

        moduleRepository.Setup(r => r.GetByTrackIdAsync(trackId, ct))
            .ReturnsAsync(new List<Module>());

        var service = CreateService(
            CreateUnitOfWork(tracks, moduleRepository).Object);

        var result = await service.GetByTrackAsync(trackId, ct);

        Assert.Empty(result);

        tracks.Verify(
            r => r.GetByIdAsync(trackId, ct),
            Times.Once);

        moduleRepository.Verify(
            r => r.GetByTrackIdAsync(trackId, ct),
            Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();

        var ct = cts.Token;
        var moduleId = Guid.NewGuid();
        var trackId = Guid.NewGuid();

        var moduleRepository = new Mock<IModuleRepository>();

        moduleRepository.Setup(r => r.GetByIdAsync(moduleId, ct))
            .ReturnsAsync(new Module
            {
                Id = moduleId,
                Title = "C# Fundamentals",
                Summary = "Introduction",
                Order = 1,
                TrackId = trackId
            });

        var service = CreateService(
            CreateUnitOfWork(
                new Mock<ITrackRepository>(),
                moduleRepository).Object);

        var result = await service.GetByIdAsync(moduleId, ct);

        Assert.Equal(moduleId, result.Id);

        moduleRepository.Verify(
            r => r.GetByIdAsync(moduleId, ct),
            Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenOrderIsInserted_ShiftsSiblingsAndSavesOnce()
    {
        var trackId = Guid.NewGuid();
        var first = new Module { Id = Guid.NewGuid(), Title = "First", Summary = "S", Order = 1, TrackId = trackId };
        var second = new Module { Id = Guid.NewGuid(), Title = "Second", Summary = "S", Order = 2, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        Module? added = null;

        tracks.Setup(r => r.GetByIdAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Track { Id = trackId, Name = "Backend", Status = TrackStatus.Draft });
        modules.Setup(r => r.GetByTrackIdForUpdateAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Module> { first, second });
        modules.Setup(r => r.AddAsync(It.IsAny<Module>(), It.IsAny<CancellationToken>()))
            .Callback<Module, CancellationToken>((module, _) => added = module)
            .Returns(Task.CompletedTask);

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await CreateService(unitOfWork.Object).CreateAsync(
            trackId,
            new CreateModuleRequest("  Inserted  ", "  Summary  ", 2, trackId));

        Assert.NotNull(added);
        Assert.Equal("Inserted", added!.Title);
        Assert.Equal("Summary", added.Summary);
        Assert.Equal(2, added.Order);
        Assert.Equal(trackId, added.TrackId);
        Assert.Equal(2, result.Order);
        Assert.Equal(3, second.Order);
        Assert.Equal(1, first.Order);
        modules.Verify(r => r.AddAsync(It.IsAny<Module>(), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenBodyTrackIdMismatchesRoute_ThrowsValidationWithoutTouchingRepositories()
    {
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<ValidationException>(() => CreateService(unitOfWork.Object).CreateAsync(
            Guid.NewGuid(),
            new CreateModuleRequest("Title", "Summary", 1, Guid.NewGuid())));

        tracks.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        modules.Verify(r => r.AddAsync(It.IsAny<Module>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenTrackIsMissing_ThrowsNotFoundException()
    {
        var trackId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        tracks.Setup(r => r.GetByIdAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Track?)null);

        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService(unitOfWork.Object).CreateAsync(
            trackId,
            new CreateModuleRequest("Title", "Summary", 1, trackId)));

        modules.Verify(r => r.AddAsync(It.IsAny<Module>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenOrderExceedsSiblingCount_ThrowsValidationWithoutSaving()
    {
        var trackId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        tracks.Setup(r => r.GetByIdAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Track { Id = trackId, Name = "Backend", Status = TrackStatus.Published });
        modules.Setup(r => r.GetByTrackIdForUpdateAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Module>
            {
                new() { Id = Guid.NewGuid(), Title = "First", Summary = "S", Order = 1, TrackId = trackId }
            });

        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<ValidationException>(() => CreateService(unitOfWork.Object).CreateAsync(
            trackId,
            new CreateModuleRequest("Title", "Summary", 5, trackId)));

        modules.Verify(r => r.AddAsync(It.IsAny<Module>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_WhenOrderChanges_ReordersSiblingsAndSavesTwice()
    {
        var trackId = Guid.NewGuid();
        var moving = new Module { Id = Guid.NewGuid(), Title = "Old", Summary = "Old", Order = 1, TrackId = trackId };
        var second = new Module { Id = Guid.NewGuid(), Title = "Second", Summary = "S", Order = 2, TrackId = trackId };
        var third = new Module { Id = Guid.NewGuid(), Title = "Third", Summary = "S", Order = 3, TrackId = trackId };
        var siblings = new List<Module> { moving, second, third };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        modules.Setup(r => r.GetByIdAsync(moving.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(moving);
        modules.Setup(r => r.GetByTrackIdForUpdateAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(siblings);

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((action, ct) => action(ct));

        var result = await CreateService(unitOfWork.Object).UpdateAsync(
            moving.Id,
            new UpdateModuleRequest("  New  ", "  New summary  ", 3, trackId));

        Assert.Equal("New", moving.Title);
        Assert.Equal("New summary", moving.Summary);
        Assert.Equal(3, moving.Order);
        Assert.Equal(1, second.Order);
        Assert.Equal(2, third.Order);
        Assert.Equal(3, result.Order);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task UpdateAsync_WhenOrderIsUnchanged_UpdatesFieldsAndSavesOnce()
    {
        var trackId = Guid.NewGuid();
        var module = new Module { Id = Guid.NewGuid(), Title = "Old", Summary = "Old", Order = 1, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        modules.Setup(r => r.GetByTrackIdForUpdateAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Module> { module });

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await CreateService(unitOfWork.Object).UpdateAsync(
            module.Id,
            new UpdateModuleRequest("New", "New summary", 1, trackId));

        Assert.Equal("New", module.Title);
        Assert.Equal(1, result.Order);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(
            u => u.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_WhenBodyTrackIdMismatchesModule_ThrowsValidationWithoutLoadingSiblings()
    {
        var trackId = Guid.NewGuid();
        var module = new Module { Id = Guid.NewGuid(), Title = "Old", Summary = "Old", Order = 1, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);

        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<ValidationException>(() => CreateService(unitOfWork.Object).UpdateAsync(
            module.Id,
            new UpdateModuleRequest("New", "New summary", 1, Guid.NewGuid())));

        modules.Verify(
            r => r.GetByTrackIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_WhenModuleIsMissing_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Module?)null);

        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService(unitOfWork.Object).UpdateAsync(
            moduleId,
            new UpdateModuleRequest("New", "New summary", 1, Guid.NewGuid())));
    }

    [Fact]
    public async Task DeleteAsync_WhenModuleIsMissing_ThrowsNotFoundException()
    {
        var moduleId = Guid.NewGuid();
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();

        modules.Setup(r => r.GetByIdAsync(moduleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Module?)null);

        var unitOfWork = CreateUnitOfWork(tracks, modules);

        await Assert.ThrowsAsync<NotFoundException>(
            () => CreateService(unitOfWork.Object).DeleteAsync(moduleId));

        modules.Verify(r => r.Remove(It.IsAny<Module>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_WhenModuleHasLessons_ThrowsConflictWithoutRemoving()
    {
        var trackId = Guid.NewGuid();
        var module = new Module { Id = Guid.NewGuid(), Title = "Module", Summary = "S", Order = 1, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        var lessons = new Mock<ILessonRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        lessons.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Lesson>
            {
                new() { Id = Guid.NewGuid(), Title = "Lesson", Content = "Content", Order = 1, ModuleId = module.Id }
            });

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);

        await Assert.ThrowsAsync<ConflictException>(
            () => CreateService(unitOfWork.Object).DeleteAsync(module.Id));

        modules.Verify(r => r.Remove(It.IsAny<Module>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_WhenModuleHasExam_ThrowsConflictWithoutRemoving()
    {
        var trackId = Guid.NewGuid();
        var module = new Module { Id = Guid.NewGuid(), Title = "Module", Summary = "S", Order = 1, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        var lessons = new Mock<ILessonRepository>();
        var exams = new Mock<IExamRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        lessons.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Lesson>());
        exams.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Exam { Id = Guid.NewGuid(), ModuleId = module.Id, Title = "Exam" });

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);
        unitOfWork.Setup(u => u.Exams).Returns(exams.Object);

        await Assert.ThrowsAsync<ConflictException>(
            () => CreateService(unitOfWork.Object).DeleteAsync(module.Id));

        modules.Verify(r => r.Remove(It.IsAny<Module>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_WhenModuleHasProgress_ThrowsConflictWithoutRemoving()
    {
        var trackId = Guid.NewGuid();
        var module = new Module { Id = Guid.NewGuid(), Title = "Module", Summary = "S", Order = 1, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        var lessons = new Mock<ILessonRepository>();
        var exams = new Mock<IExamRepository>();
        var progresses = new Mock<IUserProgressRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        lessons.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Lesson>());
        exams.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Exam?)null);
        progresses.Setup(r => r.ExistsForModuleAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);
        unitOfWork.Setup(u => u.Exams).Returns(exams.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(progresses.Object);

        await Assert.ThrowsAsync<ConflictException>(
            () => CreateService(unitOfWork.Object).DeleteAsync(module.Id));

        modules.Verify(r => r.Remove(It.IsAny<Module>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_WhenModuleIsEmpty_CompactsSiblingsAndSavesOnce()
    {
        var trackId = Guid.NewGuid();
        var first = new Module { Id = Guid.NewGuid(), Title = "First", Summary = "S", Order = 1, TrackId = trackId };
        var module = new Module { Id = Guid.NewGuid(), Title = "Module", Summary = "S", Order = 2, TrackId = trackId };
        var third = new Module { Id = Guid.NewGuid(), Title = "Third", Summary = "S", Order = 3, TrackId = trackId };
        var modules = new Mock<IModuleRepository>();
        var tracks = new Mock<ITrackRepository>();
        var lessons = new Mock<ILessonRepository>();
        var exams = new Mock<IExamRepository>();
        var progresses = new Mock<IUserProgressRepository>();

        modules.Setup(r => r.GetByIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(module);
        modules.Setup(r => r.GetByTrackIdForUpdateAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Module> { first, module, third });
        lessons.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Lesson>());
        exams.Setup(r => r.GetByModuleIdAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Exam?)null);
        progresses.Setup(r => r.ExistsForModuleAsync(module.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var unitOfWork = CreateUnitOfWork(tracks, modules);
        unitOfWork.Setup(u => u.Lessons).Returns(lessons.Object);
        unitOfWork.Setup(u => u.Exams).Returns(exams.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(progresses.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        await CreateService(unitOfWork.Object).DeleteAsync(module.Id);

        Assert.Equal(1, first.Order);
        Assert.Equal(2, third.Order);
        modules.Verify(r => r.Remove(module), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ModuleService CreateService(IUnitOfWork unitOfWork)
        => new(
            unitOfWork,
            new CreateModuleRequestValidator(),
            new UpdateModuleRequestValidator());

    private static Mock<IUnitOfWork> CreateUnitOfWork(
        Mock<ITrackRepository> tracks,
        Mock<IModuleRepository> modules)
    {
        var unitOfWork = new Mock<IUnitOfWork>();

        unitOfWork.Setup(u => u.Tracks)
            .Returns(tracks.Object);

        unitOfWork.Setup(u => u.Modules)
            .Returns(modules.Object);

        return unitOfWork;
    }
}
