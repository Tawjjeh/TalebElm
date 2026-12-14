using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class ModuleProblemEndpointsTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public ModuleProblemEndpointsTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetModuleProblems_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/modules/{Guid.NewGuid()}/problems");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_ForUnknownModule_Returns404()
    {
        var seed = await SeedAsync();
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{Guid.NewGuid()}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(TrackStatus.Draft)]
    [InlineData(TrackStatus.Archived)]
    public async Task GetModuleProblems_WhenTrackIsNotPublished_Returns404(TrackStatus status)
    {
        var seed = await SeedAsync(status);
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_ForLockedModule_Returns403()
    {
        var seed = await SeedAsync(unlocked: false);
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleProblems_WhenModuleHasNoProblems_ReturnsEmptyList()
    {
        var seed = await SeedAsync(problemCount: 0);
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(body.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task GetModuleProblems_ReturnsOrderedProblemsWithCallerCompletionState()
    {
        var seed = await SeedAsync();
        await AddCompletionAsync(seed.StudentId, seed.ProblemIds[1]);
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problems = body.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, problems.Count);
        Assert.Equal(new[] { 1, 2 }, problems.Select(p => p.GetProperty("order").GetInt32()));
        Assert.Equal(seed.ProblemIds[0], problems[0].GetProperty("id").GetGuid());
        Assert.Equal(seed.ProblemIds[1], problems[1].GetProperty("id").GetGuid());
        Assert.False(problems[0].GetProperty("isCompleted").GetBoolean());
        Assert.True(problems[1].GetProperty("isCompleted").GetBoolean());
    }

    [Fact]
    public async Task GetModuleProblems_IgnoresOtherLearnersCompletions()
    {
        var seed = await SeedAsync();
        var otherLearnerId = await SeedOtherLearnerAsync(seed.TrackId, seed.ModuleId);
        await AddCompletionAsync(otherLearnerId, seed.ProblemIds[0]);
        await AddCompletionAsync(otherLearnerId, seed.ProblemIds[1]);
        await AddCompletionAsync(seed.StudentId, seed.ProblemIds[1]);
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problems = body.RootElement.EnumerateArray().ToList();
        Assert.False(problems[0].GetProperty("isCompleted").GetBoolean());
        Assert.True(problems[1].GetProperty("isCompleted").GetBoolean());
    }

    [Fact]
    public async Task GetModuleProblems_MapsLearnerSafeFieldsOnly()
    {
        var seed = await SeedAsync();
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{seed.ModuleId}/problems", seed.StudentId);

        using var response = await client.SendAsync(request);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var first = body.RootElement.EnumerateArray().First();
        Assert.Equal("Problem 1", first.GetProperty("title").GetString());
        Assert.Equal(1, first.GetProperty("kind").GetInt32());
        Assert.Equal("1A", first.GetProperty("externalIdentifier").GetString());
        Assert.Equal(800, first.GetProperty("rating").GetInt32());
        Assert.True(first.GetProperty("isRequired").GetBoolean());
        Assert.False(first.TryGetProperty("verifiedHeadCommitSha", out _));
    }

    private HttpRequestMessage Authorized(string url, Guid userId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.Create(userId, UserRole.Student));
        return request;
    }

    private async Task<SeedResult> SeedAsync(
        TrackStatus status = TrackStatus.Published,
        bool unlocked = true,
        int problemCount = 2)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var track = new Track { Name = "Track", Description = "Track", Status = status };
        var module = new Module { Track = track, Title = "Module", Summary = "Summary", Order = 1 };
        var student = new User
        {
            Name = "Student",
            Email = $"student-{suffix}@test.com",
            PasswordHash = "hash",
            JoinedAt = DateTime.UtcNow,
            Role = UserRole.Student
        };
        db.Tracks.Add(track);
        db.Modules.Add(module);
        db.Users.Add(student);
        await db.SaveChangesAsync();

        db.TrackEnrollments.Add(new TrackEnrollment
        {
            UserId = student.Id,
            TrackId = track.Id,
            EnrolledAt = DateTimeOffset.UtcNow
        });
        db.UserProgresses.Add(new UserProgress
        {
            UserId = student.Id,
            ModuleId = module.Id,
            TrackId = track.Id,
            IsUnlocked = unlocked
        });

        var problems = Enumerable.Range(1, problemCount)
            .Select(order => new ModuleProblem
            {
                ModuleId = module.Id,
                Title = $"Problem {order}",
                Kind = ProblemKind.CodeforcesProblem,
                ExternalIdentifier = $"{order}A",
                Rating = 800,
                Order = order,
                IsRequired = true
            })
            .ToList();
        db.Set<ModuleProblem>().AddRange(problems);
        await db.SaveChangesAsync();

        return new SeedResult(track.Id, student.Id, module.Id, problems.Select(p => p.Id).ToArray());
    }

    private async Task<Guid> SeedOtherLearnerAsync(Guid trackId, Guid moduleId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var learner = new User
        {
            Name = "Other student",
            Email = $"other-{suffix}@test.com",
            PasswordHash = "hash",
            JoinedAt = DateTime.UtcNow,
            Role = UserRole.Student
        };
        db.Users.Add(learner);
        await db.SaveChangesAsync();

        db.TrackEnrollments.Add(new TrackEnrollment
        {
            UserId = learner.Id,
            TrackId = trackId,
            EnrolledAt = DateTimeOffset.UtcNow
        });
        db.UserProgresses.Add(new UserProgress
        {
            UserId = learner.Id,
            ModuleId = moduleId,
            TrackId = trackId,
            IsUnlocked = true
        });
        await db.SaveChangesAsync();

        return learner.Id;
    }

    private async Task AddCompletionAsync(Guid userId, Guid problemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var problem = await db.Set<ModuleProblem>().FirstAsync(p => p.Id == problemId);
        db.UserProblemCompletions.Add(new UserProblemCompletion(userId, problem, DateTime.UtcNow));
        await db.SaveChangesAsync();
    }

    private sealed record SeedResult(
        Guid TrackId,
        Guid StudentId,
        Guid ModuleId,
        IReadOnlyList<Guid> ProblemIds);
}
