using System.Net;
using System.Net.Http.Headers;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Exercises the track lifecycle routes through the real HTTP pipeline: the
/// <c>AdminOnly</c> policy rejects anonymous callers with 401 and Students with
/// 403, while an Admin reaches the service.
/// </summary>
public class TrackStatusAuthorizationTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public TrackStatusAuthorizationTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Publish_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/tracks/{_factory.DraftTrackId}/publish");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Publish_WithStudentToken_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(
            $"/api/tracks/{_factory.DraftTrackId}/publish",
            UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Publish_WithAdminToken_PublishesDraftTrack()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(
            $"/api/tracks/{_factory.DraftTrackId}/publish",
            UserRole.Admin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var lookup = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/tracks/{_factory.DraftTrackId}");
        lookup.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(role: UserRole.Admin));

        using var lookupResponse = await client.SendAsync(lookup);
        Assert.Equal(HttpStatusCode.OK, lookupResponse.StatusCode);
    }

    [Fact]
    public async Task Archive_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/tracks/{_factory.PublishedTrackId}/archive");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Archive_WithStudentToken_Returns403()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(
            $"/api/tracks/{_factory.PublishedTrackId}/archive",
            UserRole.Student);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Archive_WithAdminToken_ArchivesPublishedTrack()
    {
        using var client = _factory.CreateClient();
        using var request = Authorized(
            $"/api/tracks/{_factory.PublishedTrackId}/archive",
            UserRole.Admin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpRequestMessage Authorized(string route, UserRole role)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, route);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(role: role));
        return request;
    }
}
