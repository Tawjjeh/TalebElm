using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Exercises the student-facing lesson routes through the real HTTP pipeline:
/// authentication, Track publication, Module unlock state, and lesson ordering.
/// </summary>
public class LessonEndpointsTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public LessonEndpointsTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetModuleLessons_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/modules/{_factory.UnlockedModuleId}/lessons");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleLessons_ForUnknownModule_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{Guid.NewGuid()}/lessons");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleLessons_ForDraftTrackModule_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{_factory.DraftModuleId}/lessons");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleLessons_ForLockedModule_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{_factory.LockedModuleId}/lessons");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetModuleLessons_ForUnlockedModule_ReturnsLessonsInOrder()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/modules/{_factory.UnlockedModuleId}/lessons");

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lessons = body.RootElement.EnumerateArray().ToList();

        Assert.Equal(2, lessons.Count);
        Assert.Equal(_factory.FirstLessonId, lessons[0].GetProperty("id").GetGuid());
        Assert.Equal(_factory.SecondLessonId, lessons[1].GetProperty("id").GetGuid());
        Assert.Equal("Lesson 1", lessons[0].GetProperty("title").GetString());
        Assert.Equal(_factory.UnlockedModuleId, lessons[0].GetProperty("moduleId").GetGuid());
    }

    [Fact]
    public async Task GetLesson_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/lessons/{_factory.FirstLessonId}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetLesson_ForUnknownLesson_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/lessons/{Guid.NewGuid()}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetLesson_ForDraftTrackLesson_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/lessons/{_factory.DraftLessonId}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetLesson_ForLockedLesson_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/lessons/{_factory.LockedLessonId}");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetLesson_ForUnlockedLesson_ReturnsDetail()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized($"/api/lessons/{_factory.FirstLessonId}");

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lesson = body.RootElement;

        Assert.Equal(_factory.FirstLessonId, lesson.GetProperty("id").GetGuid());
        Assert.Equal(_factory.UnlockedModuleId, lesson.GetProperty("moduleId").GetGuid());
        Assert.Equal("Lesson 1", lesson.GetProperty("title").GetString());
        Assert.Equal("First lesson", lesson.GetProperty("content").GetString());
        Assert.Equal(1, lesson.GetProperty("order").GetInt32());
        Assert.Empty(lesson.GetProperty("resources").EnumerateArray());
    }

    private HttpRequestMessage Authorized(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(userId: _factory.StudentId, role: UserRole.Student));

        return request;
    }
}
