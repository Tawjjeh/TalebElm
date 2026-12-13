using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Verifies the three exam routes through the real HTTP pipeline: the
/// <c>StudentOnly</c> policy runs before the action, the learner never sees the
/// answer key, and the lock check maps a locked Module to 403.
/// </summary>
public class ExamsAuthorizationTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public ExamsAuthorizationTests(TalebElmApiFactory factory) => _factory = factory;

    [Theory]
    [InlineData("GET", "/api/exams/{0}")]
    [InlineData("POST", "/api/exams/{0}/submit")]
    [InlineData("GET", "/api/modules/{0}/exam")]
    public async Task ExamRoutes_WithoutToken_Return401(string method, string route)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), string.Format(route, Guid.NewGuid()));
        if (method == "POST")
            request.Content = SubmitBody(Guid.NewGuid());

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_WithStudentToken_Returns200WithoutAnswerKey()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/exams/{_factory.UnlockedExamId}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Module 1 exam", body);
        Assert.DoesNotContain("isCorrect", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_WithAdminToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/exams/{_factory.UnlockedExamId}", UserRole.Admin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_OnLockedModule_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/exams/{_factory.LockedExamId}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Get_WithUnknownExam_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/exams/{Guid.NewGuid()}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetByModule_WithStudentToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/modules/{_factory.UnlockedModuleId}/exam");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetByModule_OnLockedModule_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/modules/{_factory.LockedModuleId}/exam");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetByModule_WithUnknownModule_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, $"/api/modules/{Guid.NewGuid()}/exam");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Submit_OnLockedModule_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Post, $"/api/exams/{_factory.LockedExamId}/submit");
        request.Content = SubmitBody(_factory.LockedExamId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Submit_WithUnknownExam_Returns404()
    {
        var examId = Guid.NewGuid();
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Post, $"/api/exams/{examId}/submit");
        request.Content = SubmitBody(examId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Submit_WithMalformedAnswer_Returns400()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Post, $"/api/exams/{_factory.UnlockedExamId}/submit");
        request.Content = new StringContent(
            JsonSerializer.Serialize(new { examId = _factory.UnlockedExamId, answers = Array.Empty<object>() }),
            Encoding.UTF8,
            "application/json");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpRequestMessage Authorized(
        HttpMethod method,
        string route,
        UserRole role = UserRole.Student)
    {
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(userId: _factory.StudentId, role: role));
        return request;
    }

    private static StringContent SubmitBody(Guid examId) => new(
        JsonSerializer.Serialize(new { examId, answers = Array.Empty<object>() }),
        Encoding.UTF8,
        "application/json");
}
