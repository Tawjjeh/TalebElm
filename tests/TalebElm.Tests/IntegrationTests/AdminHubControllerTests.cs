using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// End-to-end HTTP integration tests for <c>/api/admin/hub/*</c> covering
/// <c>AdminOnly</c> authorization (401/403), CRUD, validation (400), missing
/// records (404), and duplicate or dependent-delete conflicts (409).
/// </summary>
public class AdminHubControllerTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AdminHubControllerTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task AdminHubRoutes_WithoutToken_Return401()
    {
        using var client = _factory.CreateClient();

        using var createRes = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest());
        using var createTech = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "Go", "go", null, (int)TechnologyKind.Language, 100));

        Assert.Equal(HttpStatusCode.Unauthorized, createRes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, createTech.StatusCode);
    }

    [Fact]
    public async Task AdminHubRoutes_WithStudentToken_Return403()
    {
        using var client = CreateClient(UserRole.Student);

        using var createRes = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest());
        using var createTech = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "Rust", "rust", null, (int)TechnologyKind.Language, 101));

        Assert.Equal(HttpStatusCode.Forbidden, createRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createTech.StatusCode);
    }

    [Fact]
    public async Task Technologies_AdminCrud_SucceedsEndToEnd()
    {
        using var client = CreateClient(UserRole.Admin);
        var slug = $"lang-{Guid.NewGuid():N}"[..20];
        var order = Random.Shared.Next(1000, 9000);

        using var createResp = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "DotNet", slug, "Root tech", (int)TechnologyKind.Language, order));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<TechnologyResponse>();
        Assert.NotNull(created);
        Assert.Equal(slug, created!.Slug);

        var updatedSlug = $"upd-{Guid.NewGuid():N}"[..20];
        using var updateResp = await client.PutAsJsonAsync(
            $"/api/admin/hub/technologies/{created.Id}",
            new UpdateTechnologyRequest(null, "DotNet Updated", updatedSlug, "Updated", (int)TechnologyKind.Language, order));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<TechnologyResponse>();
        Assert.Equal("DotNet Updated", updated!.Name);
        Assert.Equal(updatedSlug, updated.Slug);

        using var deleteResp = await client.DeleteAsync($"/api/admin/hub/technologies/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        using var deleteMissing = await client.DeleteAsync($"/api/admin/hub/technologies/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, deleteMissing.StatusCode);
    }

    [Fact]
    public async Task Resources_AdminCrudAndStatusUpdate_SucceedsEndToEnd()
    {
        using var client = CreateClient(UserRole.Admin);

        using var createResp = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(title: "EF Core Guide"));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<ResourceResponse>();
        Assert.NotNull(created);
        Assert.Equal((int)ResourceStatus.Approved, created!.Status);

        using var updateResp = await client.PutAsJsonAsync(
            $"/api/admin/hub/resources/{created.Id}",
            new UpdateResourceRequest(
                null,
                "EF Core Guide v2",
                (int)ResourceKind.Documentation,
                "https://learn.microsoft.com/ef/core",
                null,
                "en",
                (int)ResourceLevel.Intermediate,
                false));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<ResourceResponse>();
        Assert.Equal("EF Core Guide v2", updated!.Title);

        using var statusResp = await client.PutAsJsonAsync(
            $"/api/admin/hub/resources/{created.Id}/status",
            new UpdateResourceStatusRequest((int)ResourceStatus.Broken));
        Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
        var statusUpdated = await statusResp.Content.ReadFromJsonAsync<ResourceResponse>();
        Assert.Equal((int)ResourceStatus.Broken, statusUpdated!.Status);

        using var deleteResp = await client.DeleteAsync($"/api/admin/hub/resources/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);
    }

    [Fact]
    public async Task CreateResource_InvalidPayload_Returns400()
    {
        using var client = CreateClient(UserRole.Admin);

        using var badUrl = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(url: "/not-absolute"));
        using var longTitle = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(title: new string('x', 201)));
        using var longLanguage = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(language: "abcdefghijk"));

        Assert.Equal(HttpStatusCode.BadRequest, badUrl.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longLanguage.StatusCode);
    }

    [Fact]
    public async Task CreateTechnology_InvalidPayload_Returns400()
    {
        using var client = CreateClient(UserRole.Admin);

        using var badOrder = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "BadOrder", "bad-order", null, (int)TechnologyKind.Language, 0));
        using var longName = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, new string('a', 101), "ok-slug", null, (int)TechnologyKind.Language, 500));

        Assert.Equal(HttpStatusCode.BadRequest, badOrder.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longName.StatusCode);
    }

    [Fact]
    public async Task MissingEntities_Return404()
    {
        using var client = CreateClient(UserRole.Admin);
        var missingId = Guid.NewGuid();

        using var updateMissingRes = await client.PutAsJsonAsync(
            $"/api/admin/hub/resources/{missingId}",
            new UpdateResourceRequest(null, "Title", (int)ResourceKind.Article, "https://example.com", null, "en", (int)ResourceLevel.Beginner, false));
        using var statusMissingRes = await client.PutAsJsonAsync(
            $"/api/admin/hub/resources/{missingId}/status",
            new UpdateResourceStatusRequest((int)ResourceStatus.Approved));
        using var deleteMissingRes = await client.DeleteAsync($"/api/admin/hub/resources/{missingId}");
        using var resWithMissingTech = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(technologyId: missingId));
        using var techWithMissingParent = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(missingId, "Orphan", "orphan", null, (int)TechnologyKind.Framework, 1));
        using var updateMissingTech = await client.PutAsJsonAsync(
            $"/api/admin/hub/technologies/{missingId}",
            new UpdateTechnologyRequest(null, "Missing", "missing", null, (int)TechnologyKind.Language, 1));

        Assert.Equal(HttpStatusCode.NotFound, updateMissingRes.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, statusMissingRes.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deleteMissingRes.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, resWithMissingTech.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, techWithMissingParent.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, updateMissingTech.StatusCode);
    }

    [Fact]
    public async Task CreateTechnology_DuplicateSlugOrOrderUnderSameParent_Returns409()
    {
        using var client = CreateClient(UserRole.Admin);
        var parentSlug = $"parent-{Guid.NewGuid():N}"[..20];
        var parentOrder = Random.Shared.Next(20000, 30000);

        using var parentResp = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "Parent", parentSlug, null, (int)TechnologyKind.Language, parentOrder));
        Assert.Equal(HttpStatusCode.Created, parentResp.StatusCode);
        var parent = await parentResp.Content.ReadFromJsonAsync<TechnologyResponse>();

        using var firstChild = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(parent!.Id, "Child 1", "web-api", null, (int)TechnologyKind.Framework, 1));
        Assert.Equal(HttpStatusCode.Created, firstChild.StatusCode);

        using var dupSlug = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(parent.Id, "Child 2", "web-api", null, (int)TechnologyKind.Framework, 2));
        using var dupOrder = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(parent.Id, "Child 3", "ef-core", null, (int)TechnologyKind.Framework, 1));

        Assert.Equal(HttpStatusCode.Conflict, dupSlug.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, dupOrder.StatusCode);
    }

    [Fact]
    public async Task DeleteTechnology_WithChildren_Returns409()
    {
        using var client = CreateClient(UserRole.Admin);
        var parentSlug = $"delp-{Guid.NewGuid():N}"[..20];
        var parentOrder = Random.Shared.Next(30001, 40000);

        using var parentResp = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(null, "HasChild", parentSlug, null, (int)TechnologyKind.Language, parentOrder));
        var parent = await parentResp.Content.ReadFromJsonAsync<TechnologyResponse>();

        using var childResp = await client.PostAsJsonAsync(
            "/api/admin/hub/technologies",
            new CreateTechnologyRequest(parent!.Id, "Sub", "sub", null, (int)TechnologyKind.Framework, 1));
        Assert.Equal(HttpStatusCode.Created, childResp.StatusCode);

        using var deleteParent = await client.DeleteAsync($"/api/admin/hub/technologies/{parent.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deleteParent.StatusCode);
    }

    [Fact]
    public async Task DeleteResource_ReferencedByLessonResource_Returns409()
    {
        using var client = CreateClient(UserRole.Admin);

        using var createResp = await client.PostAsJsonAsync(
            "/api/admin/hub/resources",
            ValidCreateResourceRequest(title: "Lesson-linked resource"));
        var resource = await createResp.Content.ReadFromJsonAsync<ResourceResponse>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.LessonResources.Add(new LessonResource
            {
                LessonId = _factory.FirstLessonId,
                ResourceId = resource!.Id,
                Order = Random.Shared.Next(100, 9999)
            });
            await db.SaveChangesAsync();
        }

        using var deleteResp = await client.DeleteAsync($"/api/admin/hub/resources/{resource!.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deleteResp.StatusCode);
    }

    private HttpClient CreateClient(UserRole role)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(role: role));
        return client;
    }

    private static CreateResourceRequest ValidCreateResourceRequest(
        Guid? technologyId = null,
        string title = "Official Docs",
        string? url = "https://learn.microsoft.com/dotnet",
        string language = "en")
        => new(
            technologyId,
            title,
            (int)ResourceKind.Documentation,
            url,
            null,
            language,
            (int)ResourceLevel.Beginner,
            false);
}
