using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Cross-feature auth-status matrix through the real JWT middleware and shared
/// in-memory SQLite database: 401 for anonymous callers, 403 for authenticated
/// but unauthorized callers, 409 for conflicts, and no writes on denied paths.
/// </summary>
public class AuthStatusMatrixTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AuthStatusMatrixTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ProgressMe_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/progress/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ModuleLessons_WithNotEnrolledStudent_Returns403()
    {
        using var registrationClient = _factory.CreateClient();
        var fresh = await RegisterFreshStudentAsync(registrationClient);

        using var client = CreateClient(fresh.Token);
        using var response = await client.GetAsync(
            $"/api/modules/{_factory.UnlockedModuleId}/lessons");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ExamGet_OnLockedModule_Returns403()
    {
        using var client = CreateClient(StudentToken());

        using var response = await client.GetAsync($"/api/exams/{_factory.LockedExamId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ExamSubmit_OnLockedModule_Returns403AndWritesNothing()
    {
        var progressCountBefore = await CountAsync<UserProgress>();
        var progressBefore = await GetLockedProgressAsync();

        using var client = CreateClient(StudentToken());
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/exams/{_factory.LockedExamId}/submit")
        {
            Content = SubmitBody(_factory.LockedExamId)
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(progressBefore, await GetLockedProgressAsync());
        Assert.Equal(progressCountBefore, await CountAsync<UserProgress>());
    }

    [Fact]
    public async Task EnrollTwice_WithFreshStudent_Returns201Then409AndWritesOnce()
    {
        using var registrationClient = _factory.CreateClient();
        var fresh = await RegisterFreshStudentAsync(registrationClient);

        using var client = CreateClient(fresh.Token);
        var enrollmentCountBefore = await CountAsync<TrackEnrollment>();
        var progressCountBefore = await CountAsync<UserProgress>();

        using var first = await client.PostAsync(
            $"/api/tracks/{_factory.PublishedTrackId}/enrollment",
            content: null);
        using var second = await client.PostAsync(
            $"/api/tracks/{_factory.PublishedTrackId}/enrollment",
            content: null);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(enrollmentCountBefore + 1, await CountAsync<TrackEnrollment>());
        Assert.Equal(progressCountBefore + 1, await CountAsync<UserProgress>());
    }

    [Fact]
    public async Task Register_WithSeededEmail_Returns409()
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("Any", "student@example.test", "Password123"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UsersList_WithStudentToken_Returns403AndAnonymous_Returns401()
    {
        using var anonymous = _factory.CreateClient();
        using var student = CreateClient(StudentToken());

        using var anonymousResponse = await anonymous.GetAsync("/api/users");
        using var studentResponse = await student.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, studentResponse.StatusCode);
    }

    [Fact]
    public async Task CreateTrack_WithStudentToken_Returns403AndWritesNothing()
    {
        var trackCountBefore = await CountAsync<Track>();

        using var client = CreateClient(StudentToken());
        using var response = await client.PostAsJsonAsync(
            "/api/tracks",
            new CreateTrackRequest("X", "Y"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(trackCountBefore, await CountAsync<Track>());
    }

    private HttpClient CreateClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private string StudentToken() =>
        TestJwtTokenFactory.Create(userId: _factory.StudentId, role: UserRole.Student);

    private async Task<AuthTokenResponse> RegisterFreshStudentAsync(HttpClient client)
    {
        var email = $"matrix-{Guid.NewGuid():N}@example.test";
        using var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("Matrix Learner", email, "Password123"));

        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);
        return auth!;
    }

    private async Task<int> CountAsync<TEntity>() where TEntity : class
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<TEntity>().CountAsync();
    }

    private async Task<(int Score, bool PassedExam)> GetLockedProgressAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var progress = await db.UserProgresses.SingleAsync(
            p => p.UserId == _factory.StudentId && p.ModuleId == _factory.LockedModuleId);
        return (progress.Score, progress.PassedExam);
    }

    private static StringContent SubmitBody(Guid examId) => new(
        JsonSerializer.Serialize(new { examId, answers = Array.Empty<object>() }),
        Encoding.UTF8,
        "application/json");
}
