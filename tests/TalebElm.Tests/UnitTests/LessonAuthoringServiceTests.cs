using Microsoft.EntityFrameworkCore;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class LessonAuthoringServiceTests : SqliteTestBase
{
    private LessonService CreateService()
        => new(
            new UnitOfWork(DbContext),
            new StubCurrentUserService(),
            new CreateLessonRequestValidator(),
            new UpdateLessonRequestValidator());

    private async Task<Module> SeedModuleAsync()
    {
        var track = new Track
        {
            Name = "Backend Track",
            Description = "Track description",
            Status = TrackStatus.Published
        };
        var module = new Module
        {
            Track = track,
            Title = "Module 1",
            Summary = "Module summary",
            Order = 1
        };

        DbContext.Tracks.Add(track);
        DbContext.Modules.Add(module);
        await SaveChangesAsync();
        ClearTracker();
        return module;
    }

    [Fact]
    public async Task CreateThreeLessonsWithResources_DeleteMiddle_CompactsOrderAndRemovesItsResources()
    {
        var module = await SeedModuleAsync();
        var service = CreateService();

        var first = await service.CreateAsync(new CreateLessonRequest(
            "Lesson One", module.Id, 1, "Content 1", LessonType.Text));
        var second = await service.CreateAsync(new CreateLessonRequest(
            "Lesson Two", module.Id, 2, "Content 2", LessonType.Video));
        var third = await service.CreateAsync(new CreateLessonRequest(
            "Lesson Three", module.Id, 3, "Content 3", LessonType.Exercise));

        Assert.Equal(LessonType.Text, first.Type);
        Assert.Equal(LessonType.Video, second.Type);
        Assert.Equal(LessonType.Exercise, third.Type);

        // Attach shared Resources to all 3 lessons.
        var sharedResource1 = new Resource { Title = "Book 1", Kind = ResourceKind.Book, Citation = "Citation 1", Language = "en" };
        var sharedResource2 = new Resource { Title = "Docs 2", Kind = ResourceKind.Documentation, Url = "https://example.com/docs", Language = "en" };
        var sharedResource3 = new Resource { Title = "Video 3", Kind = ResourceKind.Video, Url = "https://example.com/video", Language = "en" };
        DbContext.Resources.AddRange(sharedResource1, sharedResource2, sharedResource3);
        DbContext.LessonResources.AddRange(
            new LessonResource { LessonId = first.Id, ResourceId = sharedResource1.Id, Resource = sharedResource1, Order = 1 },
            new LessonResource { LessonId = second.Id, ResourceId = sharedResource2.Id, Resource = sharedResource2, Order = 1 },
            new LessonResource { LessonId = second.Id, ResourceId = sharedResource1.Id, Resource = sharedResource1, Order = 2 },
            new LessonResource { LessonId = third.Id, ResourceId = sharedResource3.Id, Resource = sharedResource3, Order = 1 });
        await SaveChangesAsync();
        ClearTracker();

        await service.DeleteAsync(second.Id);

        await using var verificationContext = CreateContext();
        var remainingLessons = await verificationContext.Lessons
            .Where(l => l.ModuleId == module.Id)
            .OrderBy(l => l.Order)
            .ToListAsync();

        Assert.Equal(2, remainingLessons.Count);
        Assert.Equal([1, 2], remainingLessons.Select(l => l.Order).ToArray());
        Assert.Equal([first.Id, third.Id], remainingLessons.Select(l => l.Id).ToArray());
        Assert.Equal([LessonType.Text, LessonType.Exercise], remainingLessons.Select(l => l.Type).ToArray());

        // Deleted lesson's LessonResource rows are gone; other lessons' rows and shared Resources remain.
        Assert.Empty(await verificationContext.LessonResources.Where(lr => lr.LessonId == second.Id).ToListAsync());
        Assert.Single(await verificationContext.LessonResources.Where(lr => lr.LessonId == first.Id).ToListAsync());
        Assert.Single(await verificationContext.LessonResources.Where(lr => lr.LessonId == third.Id).ToListAsync());
        Assert.Equal(3, await verificationContext.Resources.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_InsertingInMiddle_ShiftsSiblingsInOneSave()
    {
        var module = await SeedModuleAsync();
        var service = CreateService();

        await service.CreateAsync(new CreateLessonRequest("First", module.Id, 1, "C1", LessonType.Text));
        await service.CreateAsync(new CreateLessonRequest("Third", module.Id, 2, "C3", LessonType.Text));
        ClearTracker();

        var inserted = await service.CreateAsync(new CreateLessonRequest("Second", module.Id, 2, "C2", LessonType.Video));
        Assert.Equal(2, inserted.Order);
        Assert.Equal(LessonType.Video, inserted.Type);

        await using var verificationContext = CreateContext();
        var ordered = await verificationContext.Lessons
            .Where(l => l.ModuleId == module.Id)
            .OrderBy(l => l.Order)
            .Select(l => new { l.Title, l.Order })
            .ToListAsync();

        Assert.Equal(["First", "Second", "Third"], ordered.Select(x => x.Title).ToArray());
        Assert.Equal([1, 2, 3], ordered.Select(x => x.Order).ToArray());
    }

    [Fact]
    public async Task UpdateAsync_ReordersAndUpdatesTypeAndContent()
    {
        var module = await SeedModuleAsync();
        var service = CreateService();

        var l1 = await service.CreateAsync(new CreateLessonRequest("L1", module.Id, 1, "C1", LessonType.Text));
        var l2 = await service.CreateAsync(new CreateLessonRequest("L2", module.Id, 2, "C2", LessonType.Text));
        var l3 = await service.CreateAsync(new CreateLessonRequest("L3", module.Id, 3, "C3", LessonType.Text));
        ClearTracker();

        var updated = await service.UpdateAsync(
            l3.Id,
            new UpdateLessonRequest("L3 Updated", module.Id, 1, "New Content", LessonType.Exercise));

        Assert.Equal("L3 Updated", updated.Title);
        Assert.Equal("New Content", updated.Content);
        Assert.Equal(1, updated.Order);
        Assert.Equal(LessonType.Exercise, updated.Type);

        await using var verificationContext = CreateContext();
        var ordered = await verificationContext.Lessons
            .Where(l => l.ModuleId == module.Id)
            .OrderBy(l => l.Order)
            .ToListAsync();

        Assert.Equal([l3.Id, l1.Id, l2.Id], ordered.Select(l => l.Id).ToArray());
        Assert.Equal([1, 2, 3], ordered.Select(l => l.Order).ToArray());
        Assert.Equal(LessonType.Exercise, ordered[0].Type);
    }

    [Fact]
    public async Task CreateUpdateDelete_WhenParentOrLessonMissing_ThrowsNotFound()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(new CreateLessonRequest("Title", Guid.NewGuid(), 1, "Body", LessonType.Text)));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(Guid.NewGuid(), new UpdateLessonRequest("Title", Guid.NewGuid(), 1, "Body", LessonType.Text)));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateAsync_ChangingModuleId_ThrowsValidationException()
    {
        var module = await SeedModuleAsync();
        var service = CreateService();
        var lesson = await service.CreateAsync(new CreateLessonRequest("L1", module.Id, 1, "C1", LessonType.Text));
        ClearTracker();

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.UpdateAsync(lesson.Id, new UpdateLessonRequest("L1", Guid.NewGuid(), 1, "C1", LessonType.Text)));
    }

    private sealed class StubCurrentUserService : ICurrentUserService
    {
        public string? UserId() => null;
    }
}
