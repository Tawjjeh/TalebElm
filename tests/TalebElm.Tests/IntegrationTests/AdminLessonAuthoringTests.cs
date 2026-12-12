using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class AdminLessonAuthoringTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AdminLessonAuthoringTests(TalebElmApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClientAs(UserRole? role)
    {
        var client = _factory.CreateClient();
        if (role.HasValue)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.Create(role: role.Value));
        }

        return client;
    }

    private async Task<Guid> CreateIsolatedModuleAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = new Track
        {
            Name = $"Authoring Track {Guid.NewGuid():N}",
            Description = "Track for lesson authoring tests",
            Status = TrackStatus.Published
        };
        var module = new Module
        {
            Track = track,
            Title = "Authoring Module",
            Summary = "Summary",
            Order = 1
        };
        db.Tracks.Add(track);
        db.Modules.Add(module);
        await db.SaveChangesAsync();
        return module.Id;
    }

    [Fact]
    public async Task WriteRoutes_WithoutToken_Return401()
    {
        using var client = CreateClientAs(null);
        var moduleId = _factory.UnlockedModuleId;
        var lessonId = _factory.FirstLessonId;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("T", moduleId, 1, "C", LessonType.Text))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(
            $"/api/lessons/{lessonId}",
            new UpdateLessonRequest("T", moduleId, 1, "C", LessonType.Text))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(
            $"/api/lessons/{lessonId}")).StatusCode);
    }

    [Fact]
    public async Task WriteRoutes_AsStudent_Return403()
    {
        using var client = CreateClientAs(UserRole.Student);
        var moduleId = _factory.UnlockedModuleId;
        var lessonId = _factory.FirstLessonId;

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("T", moduleId, 1, "C", LessonType.Text))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(
            $"/api/lessons/{lessonId}",
            new UpdateLessonRequest("T", moduleId, 1, "C", LessonType.Text))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(
            $"/api/lessons/{lessonId}")).StatusCode);
    }

    [Fact]
    public async Task CreateThreeLessonsWithResources_UpdateAndDeleteMiddle_ViaHttp_MaintainsContiguousOrder()
    {
        var moduleId = await CreateIsolatedModuleAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        // Create 3 lessons (including distinct LessonTypes)
        var create1 = await admin.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("Lesson 1", moduleId, 1, "Body 1", LessonType.Text));
        Assert.Equal(HttpStatusCode.Created, create1.StatusCode);
        var l1 = await create1.Content.ReadFromJsonAsync<LessonDetailResponse>();
        Assert.NotNull(l1);
        Assert.Equal(LessonType.Text, l1.Type);

        var create2 = await admin.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("Lesson 2", moduleId, 2, "Body 2", LessonType.Video));
        Assert.Equal(HttpStatusCode.Created, create2.StatusCode);
        var l2 = await create2.Content.ReadFromJsonAsync<LessonDetailResponse>();
        Assert.NotNull(l2);
        Assert.Equal(LessonType.Video, l2.Type);

        var create3 = await admin.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("Lesson 3", moduleId, 3, "Body 3", LessonType.Exercise));
        Assert.Equal(HttpStatusCode.Created, create3.StatusCode);
        var l3 = await create3.Content.ReadFromJsonAsync<LessonDetailResponse>();
        Assert.NotNull(l3);
        Assert.Equal(LessonType.Exercise, l3.Type);

        // Seed resources for all 3 lessons
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var r1 = new Resource { Title = "R1", Kind = ResourceKind.Book, Citation = "Cite 1", Language = "en" };
            var r2 = new Resource { Title = "R2", Kind = ResourceKind.Article, Url = "https://example.com/r2", Language = "en" };
            var r3 = new Resource { Title = "R3", Kind = ResourceKind.Video, Url = "https://example.com/r3", Language = "en" };
            db.Resources.AddRange(r1, r2, r3);
            db.LessonResources.AddRange(
                new LessonResource { LessonId = l1.Id, ResourceId = r1.Id, Resource = r1, Order = 1 },
                new LessonResource { LessonId = l2.Id, ResourceId = r2.Id, Resource = r2, Order = 1 },
                new LessonResource { LessonId = l3.Id, ResourceId = r3.Id, Resource = r3, Order = 1 });
            await db.SaveChangesAsync();
        }

        // Update lesson 3 content and type without changing order
        var update3 = await admin.PutAsJsonAsync(
            $"/api/lessons/{l3.Id}",
            new UpdateLessonRequest("Lesson 3 Revised", moduleId, 3, "Body 3 Revised", LessonType.Video));
        Assert.Equal(HttpStatusCode.OK, update3.StatusCode);
        var updated3 = await update3.Content.ReadFromJsonAsync<LessonDetailResponse>();
        Assert.NotNull(updated3);
        Assert.Equal("Lesson 3 Revised", updated3.Title);
        Assert.Equal(LessonType.Video, updated3.Type);

        // Delete the middle lesson (Order 2)
        var delete2 = await admin.DeleteAsync($"/api/lessons/{l2.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete2.StatusCode);

        // Verify DB state: remaining lessons have Order 1, 2 and deleted lesson's LessonResources are gone
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var remaining = await db.Lessons
                .Where(l => l.ModuleId == moduleId)
                .OrderBy(l => l.Order)
                .ToListAsync();

            Assert.Equal(2, remaining.Count);
            Assert.Equal([1, 2], remaining.Select(l => l.Order).ToArray());
            Assert.Equal([l1.Id, l3.Id], remaining.Select(l => l.Id).ToArray());

            Assert.Empty(await db.LessonResources.Where(lr => lr.LessonId == l2.Id).ToListAsync());
            Assert.Single(await db.LessonResources.Where(lr => lr.LessonId == l1.Id).ToListAsync());
            Assert.Single(await db.LessonResources.Where(lr => lr.LessonId == l3.Id).ToListAsync());
        }
    }

    [Fact]
    public async Task InvalidPayloadsAndMissingTargets_Return400And404()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var moduleId = await CreateIsolatedModuleAsync();

        // Missing parent module -> 404
        var missingModule = await admin.PostAsJsonAsync(
            $"/api/modules/{Guid.NewGuid()}/lessons",
            new CreateLessonRequest("Title", Guid.Empty, 1, "Content", LessonType.Text));
        Assert.Equal(HttpStatusCode.NotFound, missingModule.StatusCode);

        // Mismatched ModuleId between route and body -> 400
        var mismatchedModule = await admin.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("Title", Guid.NewGuid(), 1, "Content", LessonType.Text));
        Assert.Equal(HttpStatusCode.BadRequest, mismatchedModule.StatusCode);

        // Out-of-range Order (e.g. Order = 5 when module has 0 lessons) -> 400
        var badOrder = await admin.PostAsJsonAsync(
            $"/api/modules/{moduleId}/lessons",
            new CreateLessonRequest("Title", moduleId, 5, "Content", LessonType.Text));
        Assert.Equal(HttpStatusCode.BadRequest, badOrder.StatusCode);

        // Missing lesson on PUT / DELETE -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(
            $"/api/lessons/{Guid.NewGuid()}",
            new UpdateLessonRequest("Title", moduleId, 1, "Content", LessonType.Text))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(
            $"/api/lessons/{Guid.NewGuid()}")).StatusCode);
    }
}
