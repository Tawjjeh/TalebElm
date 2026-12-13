using Microsoft.EntityFrameworkCore;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class LessonResourceServiceTests : SqliteTestBase
{
    private LessonResourceService CreateService()
        => new(
            new UnitOfWork(DbContext),
            new CreateLessonResourceRequestValidator(),
            new UpdateLessonResourceRequestValidator());

    private async Task<Lesson> SeedLessonAsync()
    {
        var track = new Track { Name = "Track", Description = "Desc", Status = TrackStatus.Published };
        var module = new Module { Track = track, Title = "Mod", Summary = "Sum", Order = 1 };
        var lesson = new Lesson { Module = module, Title = "Lesson", Content = "Body", Order = 1 };
        DbContext.Tracks.Add(track);
        DbContext.Modules.Add(module);
        DbContext.Lessons.Add(lesson);
        await SaveChangesAsync();
        ClearTracker();
        return lesson;
    }

    [Fact]
    public async Task AddUpdateAndRemove_CompactsSiblingOrdersAndPreservesSharedResource()
    {
        var lesson = await SeedLessonAsync();
        var service = CreateService();

        var r1 = await service.AddAsync(lesson.Id, new CreateLessonResourceRequest(
            "Book One", LessonResourceKind.Book, null, "Clean Code, Ch. 1", 1));
        var r2 = await service.AddAsync(lesson.Id, new CreateLessonResourceRequest(
            "Docs Two", LessonResourceKind.Documentation, "https://learn.microsoft.com/dotnet", null, 2));
        var r3 = await service.AddAsync(lesson.Id, new CreateLessonResourceRequest(
            "Video Three", LessonResourceKind.Video, "http://example.com/watch", "Optional note", 3));

        Assert.Equal(1, r1.Order);
        Assert.Equal(2, r2.Order);
        Assert.Equal(3, r3.Order);
        Assert.Equal("Clean Code, Ch. 1", r1.Citation);
        Assert.Null(r1.Url);

        ClearTracker();

        // Update r3: move to Order 1 and switch to Article
        var updated = await service.UpdateAsync(lesson.Id, r3.Id, new UpdateLessonResourceRequest(
            "Video Three Updated", LessonResourceKind.Article, "https://example.com/article", null, 1));
        Assert.Equal(1, updated.Order);
        Assert.Equal(LessonResourceKind.Article, updated.Kind);

        ClearTracker();

        // Remove middle item (now r1 at Order 2)
        await service.RemoveAsync(lesson.Id, r1.Id);

        await using var verify = CreateContext();
        var remaining = await verify.LessonResources
            .Include(x => x.Resource)
            .Where(x => x.LessonId == lesson.Id)
            .OrderBy(x => x.Order)
            .ToListAsync();

        Assert.Equal(2, remaining.Count);
        Assert.Equal([1, 2], remaining.Select(x => x.Order).ToArray());
        Assert.Equal([r3.Id, r2.Id], remaining.Select(x => x.Id).ToArray());
        // Shared Resource rows are preserved (join row removed, not shared resource).
        Assert.Equal(3, await verify.Resources.CountAsync());
    }

    [Theory]
    [InlineData("/relative/path", null)]
    [InlineData("ftp://example.com/file", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("not a url", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData(null, "   ")]
    [InlineData("/relative/path", "Valid citation still rejects bad URL")]
    public async Task AddAsync_InvalidUrlOrMissingBothUrlAndCitation_ThrowsValidationException(
        string? url,
        string? citation)
    {
        var lesson = await SeedLessonAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.AddAsync(lesson.Id, new CreateLessonResourceRequest(
                "Bad Resource", LessonResourceKind.Article, url, citation, 1)));
    }

    [Fact]
    public async Task AddUpdateRemove_MissingLessonOrResource_ThrowsNotFound()
    {
        var lesson = await SeedLessonAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.AddAsync(Guid.NewGuid(), new CreateLessonResourceRequest(
                "Docs", LessonResourceKind.Documentation, "https://example.com", null, 1)));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(lesson.Id, Guid.NewGuid(), new UpdateLessonResourceRequest(
                "Docs", LessonResourceKind.Documentation, "https://example.com", null, 1)));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.RemoveAsync(lesson.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task DatabaseConstraint_ResourceWithoutUrlOrCitation_ThrowsDbUpdateException()
    {
        DbContext.Resources.Add(new Resource
        {
            Title = "Empty Resource",
            Kind = ResourceKind.Article,
            Language = "en",
            Url = null,
            Citation = null
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveChangesAsync());
    }

    [Fact]
    public async Task DatabaseConstraint_ResourceWithWhitespaceUrlAndCitation_ThrowsDbUpdateException()
    {
        DbContext.Resources.Add(new Resource
        {
            Title = "Whitespace Resource",
            Kind = ResourceKind.Article,
            Language = "en",
            Url = "   ",
            Citation = "   "
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveChangesAsync());
    }
}
