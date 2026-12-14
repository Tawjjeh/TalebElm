using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

public class AdminTasksControllerTests : IClassFixture<TalebElmApiFactory>
{
    private const string CommitSha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string WorkflowSha1 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string TreeSha1 = "cccccccccccccccccccccccccccccccccccccccc";
    private const string CommitSha2 = "1111111111111111111111111111111111111111";

    private readonly TalebElmApiFactory _factory;

    public AdminTasksControllerTests(TalebElmApiFactory factory)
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

    [Fact]
    public async Task AllEndpoints_WithoutToken_Return401()
    {
        using var client = CreateClientAs(null);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/admin/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/admin/tasks",
            new CreateGitHubTaskRequest("Tawjjeh/task-anon"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync($"/api/admin/tasks/{id}",
            new UpdateGitHubTaskRequest("Tawjjeh/task-anon", "test.yml"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"/api/admin/tasks/{id}/versions",
            new CreateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync($"/api/admin/tasks/{id}/versions/{id}",
            new UpdateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1, TaskVersionStatus.Retired))).StatusCode);
    }

    [Fact]
    public async Task AllEndpoints_AsStudent_Return403()
    {
        using var client = CreateClientAs(UserRole.Student);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/admin/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/tasks",
            new CreateGitHubTaskRequest("Tawjjeh/task-student"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/admin/tasks/{id}",
            new UpdateGitHubTaskRequest("Tawjjeh/task-student", "test.yml"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/admin/tasks/{id}/versions",
            new CreateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/admin/tasks/{id}/versions/{id}",
            new UpdateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1, TaskVersionStatus.Retired))).StatusCode);
    }

    [Fact]
    public async Task FullAuthoringLifecycle_AsAdmin_SucceedsAndEnforcesRules()
    {
        using var admin = CreateClientAs(UserRole.Admin);

        // 1. Create GitHubTask
        var createResponse = await admin.PostAsJsonAsync(
            "/api/admin/tasks",
            new CreateGitHubTaskRequest("Tawjjeh/task-http-server-template", "test.yml", 10));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdTask = await createResponse.Content.ReadFromJsonAsync<GitHubTaskResponse>();
        Assert.NotNull(createdTask);
        Assert.Equal("Tawjjeh/task-http-server-template", createdTask.TemplateRepository);
        Assert.Equal("test.yml", createdTask.WorkflowFileName);
        Assert.Equal(10, createdTask.MinPassingTests);

        // 2. List tasks includes created task
        var listResponse = await admin.GetAsync("/api/admin/tasks");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var tasks = await listResponse.Content.ReadFromJsonAsync<List<GitHubTaskResponse>>();
        Assert.NotNull(tasks);
        Assert.Contains(tasks, t => t.Id == createdTask.Id);

        // 3. Update GitHubTask
        var updateResponse = await admin.PutAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}",
            new UpdateGitHubTaskRequest("Tawjjeh/task-http-server-v2", "verify.yml", 15));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updatedTask = await updateResponse.Content.ReadFromJsonAsync<GitHubTaskResponse>();
        Assert.NotNull(updatedTask);
        Assert.Equal("Tawjjeh/task-http-server-v2", updatedTask.TemplateRepository);
        Assert.Equal("verify.yml", updatedTask.WorkflowFileName);
        Assert.Equal(15, updatedTask.MinPassingTests);

        // 4. Create Active TaskVersion
        var v1Response = await admin.PostAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions",
            new CreateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1, TaskVersionStatus.Active));
        Assert.Equal(HttpStatusCode.Created, v1Response.StatusCode);
        var v1 = await v1Response.Content.ReadFromJsonAsync<TaskVersionResponse>();
        Assert.NotNull(v1);
        Assert.Equal(TaskVersionStatus.Active, v1.Status);

        // 5. Duplicate Active TaskVersion -> 409 Conflict
        var duplicateActiveResponse = await admin.PostAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions",
            new CreateTaskVersionRequest("v2.0.0", CommitSha2, WorkflowSha1, TreeSha1, TaskVersionStatus.Active));
        Assert.Equal(HttpStatusCode.Conflict, duplicateActiveResponse.StatusCode);

        // 6. Add Deprecated version -> 201 Created
        var v2Response = await admin.PostAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions",
            new CreateTaskVersionRequest("v2.0.0", CommitSha2, WorkflowSha1, TreeSha1, TaskVersionStatus.Deprecated));
        Assert.Equal(HttpStatusCode.Created, v2Response.StatusCode);
        var v2 = await v2Response.Content.ReadFromJsonAsync<TaskVersionResponse>();
        Assert.NotNull(v2);

        // 7. Promote v2 to Active while v1 is Active -> 409 Conflict
        var conflictPromote = await admin.PutAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions/{v2.Id}",
            new UpdateTaskVersionRequest("v2.0.0", CommitSha2, WorkflowSha1, TreeSha1, TaskVersionStatus.Active));
        Assert.Equal(HttpStatusCode.Conflict, conflictPromote.StatusCode);

        // 8. Deprecate v1, then promote v2 to Active -> 200 OK
        var deprecateV1 = await admin.PutAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions/{v1.Id}",
            new UpdateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1, TaskVersionStatus.Deprecated));
        Assert.Equal(HttpStatusCode.OK, deprecateV1.StatusCode);

        var activateV2 = await admin.PutAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions/{v2.Id}",
            new UpdateTaskVersionRequest("v2.0.0", CommitSha2, WorkflowSha1, TreeSha1, TaskVersionStatus.Active));
        Assert.Equal(HttpStatusCode.OK, activateV2.StatusCode);
        var activatedV2 = await activateV2.Content.ReadFromJsonAsync<TaskVersionResponse>();
        Assert.NotNull(activatedV2);
        Assert.Equal(TaskVersionStatus.Active, activatedV2.Status);

        // 9. GetById returns task detail with both versions
        var detailResponse = await admin.GetAsync($"/api/admin/tasks/{createdTask.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<GitHubTaskDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Versions.Count);
        Assert.Contains(detail.Versions, v => v.Id == v1.Id && v.Status == TaskVersionStatus.Deprecated);
        Assert.Contains(detail.Versions, v => v.Id == v2.Id && v.Status == TaskVersionStatus.Active);
    }

    [Fact]
    public async Task ValidationFailures_Return400WithFieldErrors()
    {
        using var admin = CreateClientAs(UserRole.Admin);

        var badTaskResponse = await admin.PostAsJsonAsync(
            "/api/admin/tasks",
            new CreateGitHubTaskRequest("   ", "test.yml", 0));

        Assert.Equal(HttpStatusCode.BadRequest, badTaskResponse.StatusCode);
        using (var doc = JsonDocument.Parse(await badTaskResponse.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.TryGetProperty("errors", out var errors));
            Assert.True(errors.TryGetProperty("templateRepository", out _));
            Assert.True(errors.TryGetProperty("minPassingTests", out _));
        }

        var createdTask = await (await admin.PostAsJsonAsync(
            "/api/admin/tasks",
            new CreateGitHubTaskRequest("Tawjjeh/task-validation"))).Content.ReadFromJsonAsync<GitHubTaskResponse>();
        Assert.NotNull(createdTask);

        var badVersionResponse = await admin.PostAsJsonAsync(
            $"/api/admin/tasks/{createdTask.Id}/versions",
            new CreateTaskVersionRequest("v1", "bad-sha", WorkflowSha1, TreeSha1, (TaskVersionStatus)99));

        Assert.Equal(HttpStatusCode.BadRequest, badVersionResponse.StatusCode);
        using (var doc = JsonDocument.Parse(await badVersionResponse.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.TryGetProperty("errors", out var errors));
            Assert.True(errors.TryGetProperty("commitSha", out _));
            Assert.True(errors.TryGetProperty("status", out _));
        }
    }

    [Fact]
    public async Task MissingTaskOrVersion_Returns404()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var missingTaskId = Guid.NewGuid();
        var missingVersionId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/admin/tasks/{missingTaskId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/admin/tasks/{missingTaskId}",
            new UpdateGitHubTaskRequest("Tawjjeh/task-404", "test.yml"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/admin/tasks/{missingTaskId}/versions",
            new CreateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/admin/tasks/{missingTaskId}/versions/{missingVersionId}",
            new UpdateTaskVersionRequest("v1.0.0", CommitSha1, WorkflowSha1, TreeSha1, TaskVersionStatus.Retired))).StatusCode);
    }
}
