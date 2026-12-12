using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class ModuleProblemsControllerTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public ModuleProblemsControllerTests(TalebElmApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateStudentClient(Guid? userId = null)
    {
        var client = _factory.CreateClient();
        var effectiveUserId = userId ?? _factory.StudentId;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.Create(userId: effectiveUserId, role: UserRole.Student));
        return client;
    }

    [Fact]
    public async Task GetModuleProblems_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync($"/api/modules/{_factory.UnlockedModuleId}/problems");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_MissingOrDraftModule_Returns404()
    {
        using var client = CreateStudentClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/modules/{Guid.NewGuid()}/problems")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/modules/{_factory.DraftModuleId}/problems")).StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_LockedModuleOrUnenrolledStudent_Returns403()
    {
        using var enrolledClient = CreateStudentClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await enrolledClient.GetAsync($"/api/modules/{_factory.LockedModuleId}/problems")).StatusCode);

        using var unenrolledClient = CreateStudentClient(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await unenrolledClient.GetAsync($"/api/modules/{_factory.UnlockedModuleId}/problems")).StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_UnlockedModule_ReturnsOrderedProblemsWithIsolatedCompletionAndNoHashes()
    {
        Guid moduleId;
        Guid learnerAId;
        Guid learnerBId;
        Guid problem1Id;
        Guid problem2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var learnerA = new User { Name = "A", Email = $"mp-a-{Guid.NewGuid():N}@test.local", PasswordHash = "h", Role = UserRole.Student };
            var learnerB = new User { Name = "B", Email = $"mp-b-{Guid.NewGuid():N}@test.local", PasswordHash = "h", Role = UserRole.Student };
            var track = new Track { Name = $"MP Track {Guid.NewGuid():N}", Description = "Desc", Status = TrackStatus.Published };
            var module = new Module { Track = track, Title = "MP Module", Summary = "Sum", Order = 1 };
            var ghTask = new GitHubTask { TemplateRepository = "Tawjjeh/task-demo", WorkflowFileName = "test.yml" };

            db.Users.AddRange(learnerA, learnerB);
            db.Tracks.Add(track);
            db.Modules.Add(module);
            db.GitHubTasks.Add(ghTask);
            db.TrackEnrollments.AddRange(
                new TrackEnrollment { User = learnerA, Track = track, EnrolledAt = DateTimeOffset.UtcNow },
                new TrackEnrollment { User = learnerB, Track = track, EnrolledAt = DateTimeOffset.UtcNow });
            db.UserProgresses.AddRange(
                new UserProgress { User = learnerA, Module = module, TrackId = track.Id, IsUnlocked = true },
                new UserProgress { User = learnerB, Module = module, TrackId = track.Id, IsUnlocked = true });

            var p1 = new ModuleProblem
            {
                Module = module,
                Title = "Way Too Long Words",
                Kind = ProblemKind.CodeforcesProblem,
                ExternalIdentifier = "71A",
                Rating = 800,
                Order = 1,
                IsRequired = true
            };
            var p2 = new ModuleProblem
            {
                Module = module,
                Title = "Demo GitHub Task",
                Kind = ProblemKind.GitHubTask,
                ExternalIdentifier = "task-demo",
                GitHubTask = ghTask,
                Order = 2,
                IsRequired = false
            };
            db.ModuleProblems.AddRange(p1, p2);
            await db.SaveChangesAsync();

            db.UserProblemCompletions.Add(new UserProblemCompletion(learnerA.Id, p1, DateTime.UtcNow, "99999"));
            await db.SaveChangesAsync();

            moduleId = module.Id;
            learnerAId = learnerA.Id;
            learnerBId = learnerB.Id;
            problem1Id = p1.Id;
            problem2Id = p2.Id;
        }

        using var clientA = CreateStudentClient(learnerAId);
        var respA = await clientA.GetAsync($"/api/modules/{moduleId}/problems");
        Assert.Equal(HttpStatusCode.OK, respA.StatusCode);
        var rawA = await respA.Content.ReadAsStringAsync();
        Assert.DoesNotContain("workflowFileSha", rawA, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("testTreeSha", rawA, StringComparison.OrdinalIgnoreCase);

        var problemsA = await clientA.GetFromJsonAsync<List<ModuleProblemResponse>>($"/api/modules/{moduleId}/problems");
        Assert.NotNull(problemsA);
        Assert.Equal([problem1Id, problem2Id], problemsA.Select(p => p.Id).ToArray());
        Assert.True(problemsA[0].IsCompleted);
        Assert.False(problemsA[1].IsCompleted);

        using var clientB = CreateStudentClient(learnerBId);
        var problemsB = await clientB.GetFromJsonAsync<List<ModuleProblemResponse>>($"/api/modules/{moduleId}/problems");
        Assert.NotNull(problemsB);
        Assert.All(problemsB, p => Assert.False(p.IsCompleted));
    }

    [Fact]
    public async Task GetModuleProblems_UnlockedModuleWithNoProblems_ReturnsEmptyArray()
    {
        using var client = CreateStudentClient();

        var response = await client.GetAsync($"/api/modules/{_factory.UnlockedModuleId}/problems");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var problems = await response.Content.ReadFromJsonAsync<List<ModuleProblemResponse>>();
        Assert.NotNull(problems);
        Assert.Empty(problems);
    }
}
