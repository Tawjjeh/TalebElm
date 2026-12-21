using System.Net;
using System.Net.Http.Headers;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Verifies that <c>GET /api/tracks</c> goes through the <c>StudentOnly</c>
/// policy: an anonymous caller is rejected before the track service runs.
/// </summary>
public class TrackListAuthorizationTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public TrackListAuthorizationTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetTracks_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/tracks?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetTracks_WithStudentToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetTracks_WithAdminToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(UserRole.Admin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private HttpRequestMessage Authorized(UserRole role)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/tracks?page=1&pageSize=20");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(userId: _factory.StudentId, role: role));
        return request;
    }
}
