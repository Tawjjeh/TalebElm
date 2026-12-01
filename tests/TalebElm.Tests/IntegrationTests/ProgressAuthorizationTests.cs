using System.Net;
using System.Net.Http.Headers;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Verifies the progress routes through the real HTTP pipeline: the
/// <c>StudentOnly</c> policy rejects anonymous callers and admits both
/// <c>Student</c> and <c>Admin</c>, and a missing Track maps to 404.
/// </summary>
public class ProgressAuthorizationTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public ProgressAuthorizationTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetMyProgress_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/progress/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMyProgress_WithStudentToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, "/api/progress/me", UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetMyProgress_WithAdminToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(HttpMethod.Get, "/api/progress/me", UserRole.Admin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetByTrack_WithUnknownTrack_Returns404()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(
            HttpMethod.Get,
            $"/api/progress/me/tracks/{Guid.NewGuid()}",
            UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static HttpRequestMessage Authorized(
        HttpMethod method,
        string route,
        UserRole role)
    {
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(role: role));
        return request;
    }
}
