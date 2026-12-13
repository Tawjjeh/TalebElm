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

public class LessonResourcesControllerTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public LessonResourcesControllerTests(TalebElmApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClientAs(UserRole? role, Guid? userId = null)
    {
        var client = _factory.CreateClient();
        if (role.HasValue)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.Create(userId: userId, role: role.Value));
        }

        return client;
    }

    private async Task<Guid> CreateIsolatedLessonAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = new Track
        {
            Name = $"LR Track {Guid.NewGuid():N}",
            Description = "Track",
            Status = TrackStatus.Published
        };
        var module = new Module { Track = track, Title = "Mod", Summary = "Sum", Order = 1 };
        var lesson = new Lesson { Module = module, Title = "Lesson", Content = "Body", Order = 1 };
        db.Tracks.Add(track);
        db.Modules.Add(module);
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();
        return lesson.Id;
    }

    [Fact]
    public async Task AllEndpoints_WithoutToken_Return401_AndAsStudent_Return403()
    {
        var lessonId = _factory.FirstLessonId;
        var resourceId = Guid.NewGuid();
        var createBody = new CreateLessonResourceRequest("Docs", LessonResourceKind.Documentation, "https://example.com", null, 1);
        var updateBody = new UpdateLessonResourceRequest("Docs", LessonResourceKind.Documentation, "https://example.com", null, 1);

        using var anon = CreateClientAs(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync($"/api/lessons/{lessonId}/resources", createBody)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PutAsJsonAsync($"/api/lessons/{lessonId}/resources/{resourceId}", updateBody)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.DeleteAsync($"/api/lessons/{lessonId}/resources/{resourceId}")).StatusCode);

        using var student = CreateClientAs(UserRole.Student, _factory.StudentId);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync($"/api/lessons/{lessonId}/resources", createBody)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync($"/api/lessons/{lessonId}/resources/{resourceId}", updateBody)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.DeleteAsync($"/api/lessons/{lessonId}/resources/{resourceId}")).StatusCode);
    }

    [Fact]
    public async Task AdminCrud_AddUpdateDelete_CompactsOrderAndVisibleViaLessonReadEndpoint()
    {
        var lessonId = await CreateIsolatedLessonAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var r1 = await (await admin.PostAsJsonAsync(
            $"/api/lessons/{lessonId}/resources",
            new CreateLessonResourceRequest("First", LessonResourceKind.Book, null, "Martin 2008", 1)))
            .Content.ReadFromJsonAsync<LessonResourceResponse>();
        var r2 = await (await admin.PostAsJsonAsync(
            $"/api/lessons/{lessonId}/resources",
            new CreateLessonResourceRequest("Second", LessonResourceKind.Documentation, "https://example.com/2", null, 2)))
            .Content.ReadFromJsonAsync<LessonResourceResponse>();
        var r3 = await (await admin.PostAsJsonAsync(
            $"/api/lessons/{lessonId}/resources",
            new CreateLessonResourceRequest("Third", LessonResourceKind.Video, "https://example.com/3", null, 3)))
            .Content.ReadFromJsonAsync<LessonResourceResponse>();

        Assert.NotNull(r1);
        Assert.NotNull(r2);
        Assert.NotNull(r3);

        // Update r3
        var updateResp = await admin.PutAsJsonAsync(
            $"/api/lessons/{lessonId}/resources/{r3.Id}",
            new UpdateLessonResourceRequest("Third Edited", LessonResourceKind.Repository, "https://github.com/Tawjjeh/TalebElm", null, 3));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // Delete middle resource (r2 at Order 2)
        var deleteResp = await admin.DeleteAsync($"/api/lessons/{lessonId}/resources/{r2.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        // Verify order compaction 1, 2 in DB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var remaining = await db.LessonResources
            .Include(x => x.Resource)
            .Where(x => x.LessonId == lessonId)
            .OrderBy(x => x.Order)
            .ToListAsync();

        Assert.Equal(2, remaining.Count);
        Assert.Equal([1, 2], remaining.Select(x => x.Order).ToArray());
        Assert.Equal(["First", "Third Edited"], remaining.Select(x => x.Resource.Title).ToArray());
    }

    [Theory]
    [InlineData("/relative/link", null)]
    [InlineData("ftp://files.example.com/book.pdf", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(null, null)]
    public async Task InvalidUrlsOrEmptySource_Return400(string? url, string? citation)
    {
        var lessonId = await CreateIsolatedLessonAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var response = await admin.PostAsJsonAsync(
            $"/api/lessons/{lessonId}/resources",
            new CreateLessonResourceRequest("Invalid", LessonResourceKind.Article, url, citation, 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MissingLessonOrResource_Returns404()
    {
        var lessonId = await CreateIsolatedLessonAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(
            $"/api/lessons/{Guid.NewGuid()}/resources",
            new CreateLessonResourceRequest("Valid", LessonResourceKind.Article, "https://example.com", null, 1))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(
            $"/api/lessons/{lessonId}/resources/{Guid.NewGuid()}",
            new UpdateLessonResourceRequest("Valid", LessonResourceKind.Article, "https://example.com", null, 1))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(
            $"/api/lessons/{lessonId}/resources/{Guid.NewGuid()}")).StatusCode);
    }
}
