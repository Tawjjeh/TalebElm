using System.Net;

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
}
