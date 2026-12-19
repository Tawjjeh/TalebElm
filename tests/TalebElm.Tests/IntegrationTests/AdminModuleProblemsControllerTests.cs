using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Exercises the admin ModuleProblem routes through the real HTTP pipeline: the
/// <c>AdminOnly</c> policy (401 / 403), the service rules (400 / 404 / 409) and the
/// happy paths. Tests share one database, so each one uses its own order number.
/// </summary>
public class AdminModuleProblemsControllerTests : IClassFixture<TalebElmApiFactory>
{
    private static int _nextOrder = 100;

    private readonly TalebElmApiFactory _factory;

    public AdminModuleProblemsControllerTests(TalebElmApiFactory factory) => _factory = factory;

    // ---- authorization -------------------------------------------------

    [Theory]
    [InlineData("GET", "/api/admin/modules/{id}/problems")]
    [InlineData("POST", "/api/admin/modules/{id}/problems")]
    [InlineData("PUT", "/api/admin/problems/{id}")]
    [InlineData("DELETE", "/api/admin/problems/{id}")]
    public async Task Routes_WithoutToken_Return401(string method, string route)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), WithId(route));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/admin/modules/{id}/problems")]
    [InlineData("POST", "/api/admin/modules/{id}/problems")]
    [InlineData("PUT", "/api/admin/problems/{id}")]
    [InlineData("DELETE", "/api/admin/problems/{id}")]
    public async Task Routes_WithStudentToken_Return403(string method, string route)
    {
        using var client = _factory.CreateClient();
        using var request = Send(new HttpMethod(method), WithId(route), UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---- create / list -------------------------------------------------

    [Fact]
    public async Task Create_CodeforcesProblem_Returns201AndAppearsInTheList()
    {
        using var client = _factory.CreateClient();
        var order = NextOrder();

        using var created = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(_factory.LockedModuleId), NewRequest(order)));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = await ReadIdAsync(created);

        using var list = await client.SendAsync(Admin(HttpMethod.Get, ModuleRoute(_factory.LockedModuleId)));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await list.Content.ReadAsStreamAsync());
        Assert.Contains(doc.RootElement.EnumerateArray(), item => item.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Create_GitHubTaskProblem_Returns201()
    {
        using var client = _factory.CreateClient();
        var taskId = await SeedGitHubTaskAsync();
        var request = new ModuleProblemRequest(
            "Build a REST API", ProblemKind.GitHubTask, "rest-api", taskId, NextOrder());

        using var response = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(_factory.LockedModuleId), request));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Create_InvalidBody_Returns400()
    {
        using var client = _factory.CreateClient();

        using var response = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(_factory.LockedModuleId), NewRequest(NextOrder(), title: "")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_DuplicateOrder_Returns409()
    {
        using var client = _factory.CreateClient();
        var order = NextOrder();
        await CreateAsync(_factory.LockedModuleId, order);

        using var response = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(_factory.LockedModuleId), NewRequest(order)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Create_UnknownModule_Returns404()
    {
        using var client = _factory.CreateClient();

        using var response = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(Guid.NewGuid()), NewRequest(NextOrder())));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task List_UnknownModule_Returns404()
    {
        using var client = _factory.CreateClient();

        using var response = await client.SendAsync(Admin(HttpMethod.Get, ModuleRoute(Guid.NewGuid())));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_UnknownGitHubTask_Returns400()
    {
        using var client = _factory.CreateClient();
        var request = new ModuleProblemRequest(
            "Build a REST API", ProblemKind.GitHubTask, "rest-api", Guid.NewGuid(), NextOrder());

        using var response = await client.SendAsync(Admin(
            HttpMethod.Post, ModuleRoute(_factory.LockedModuleId), request));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---- update --------------------------------------------------------

    [Fact]
    public async Task Update_ValidBody_Returns200()
    {
        using var client = _factory.CreateClient();
        var id = await CreateAsync(_factory.DraftModuleId, NextOrder());

        using var response = await client.SendAsync(Admin(
            HttpMethod.Put, ProblemRoute(id), NewRequest(NextOrder(), title: "Renamed")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Update_UnknownProblem_Returns404()
    {
        using var client = _factory.CreateClient();

        using var response = await client.SendAsync(Admin(
            HttpMethod.Put, ProblemRoute(Guid.NewGuid()), NewRequest(NextOrder())));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_InvalidBody_Returns400()
    {
        using var client = _factory.CreateClient();
        var id = await CreateAsync(_factory.DraftModuleId, NextOrder());

        using var response = await client.SendAsync(Admin(
            HttpMethod.Put, ProblemRoute(id), NewRequest(order: 0)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_ToAnotherProblemsOrder_Returns409()
    {
        using var client = _factory.CreateClient();
        var takenOrder = NextOrder();
        await CreateAsync(_factory.DraftModuleId, takenOrder);
        var id = await CreateAsync(_factory.DraftModuleId, NextOrder());

        using var response = await client.SendAsync(Admin(
            HttpMethod.Put, ProblemRoute(id), NewRequest(takenOrder)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---- delete --------------------------------------------------------

    [Fact]
    public async Task Delete_Existing_Returns204AndRemovesIt()
    {
        using var client = _factory.CreateClient();
        var id = await CreateAsync(_factory.DraftModuleId, NextOrder());

        using var response = await client.SendAsync(Admin(HttpMethod.Delete, ProblemRoute(id)));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var again = await client.SendAsync(Admin(HttpMethod.Delete, ProblemRoute(id)));
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task Delete_UnknownProblem_Returns404()
    {
        using var client = _factory.CreateClient();

        using var response = await client.SendAsync(Admin(HttpMethod.Delete, ProblemRoute(Guid.NewGuid())));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_WhenALearnerCompletedIt_Returns409()
    {
        using var client = _factory.CreateClient();
        // The seeded student has progress on the unlocked Module only.
        var id = await CreateAsync(_factory.UnlockedModuleId, NextOrder());
        await SeedCompletionAsync(id);

        using var response = await client.SendAsync(Admin(HttpMethod.Delete, ProblemRoute(id)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---- helpers -------------------------------------------------------

    private static int NextOrder() => Interlocked.Increment(ref _nextOrder);

    private static string WithId(string route) => route.Replace("{id}", Guid.NewGuid().ToString());

    private static string ModuleRoute(Guid moduleId) => $"/api/admin/modules/{moduleId}/problems";

    private static string ProblemRoute(Guid problemId) => $"/api/admin/problems/{problemId}";

    private static ModuleProblemRequest NewRequest(int order, string title = "Watermelon")
        => new(title, ProblemKind.CodeforcesProblem, "4A", null, order);

    private static HttpRequestMessage Admin(HttpMethod method, string route, object? body = null)
        => Send(method, route, UserRole.Admin, body);

    private static HttpRequestMessage Send(HttpMethod method, string route, UserRole role, object? body = null)
    {
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(role: role));
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return request;
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response)
    {
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateAsync(Guid moduleId, int order)
    {
        using var client = _factory.CreateClient();
        using var request = Admin(HttpMethod.Post, ModuleRoute(moduleId), NewRequest(order));
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadIdAsync(response);
    }

    private async Task<Guid> SeedGitHubTaskAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var task = new GitHubTask { TemplateRepository = "org/template" };
        db.Set<GitHubTask>().Add(task);
        await db.SaveChangesAsync();
        return task.Id;
    }

    private async Task SeedCompletionAsync(Guid problemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var problem = await db.Set<ModuleProblem>().SingleAsync(p => p.Id == problemId);
        db.UserProblemCompletions.Add(new UserProblemCompletion(_factory.StudentId, problem, DateTime.UtcNow));
        await db.SaveChangesAsync();
    }
}
