using System.Net;
using System.Text;
using Polly.Timeout;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Services;

namespace TalebElm.Tests.UnitTests;

public class CodeforcesClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            LastRequest = request;
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK)
        => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static (CodeforcesClient Client, FakeHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakeHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://codeforces.com/api/") };
        return (new CodeforcesClient(http), handler);
    }

    // ---------- user.info ----------

    [Fact]
    public async Task GetUserProfileAsync_ReturnsProfile_WhenOk()
    {
        var (client, _) = Create(_ => Json("""{"status":"OK","result":[{"handle":"tourist","firstName":"Gennady","rating":3800}]}"""));

        var user = await client.GetUserProfileAsync("tourist");

        Assert.NotNull(user);
        Assert.Equal("tourist", user!.Handle);
        Assert.Equal("Gennady", user.FirstName);
    }

    [Fact]
    public async Task GetUserProfileAsync_ReturnsNull_WhenHandleNotFound()
    {
        var (client, _) = Create(_ => Json("""{"status":"FAILED","comment":"handles: User with handle nobody not found"}"""));

        Assert.Null(await client.GetUserProfileAsync("nobody"));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetUserProfileAsync_MapsOutageToExternalServiceUnavailable(HttpStatusCode code)
    {
        var (client, _) = Create(_ => Json("{}", code));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserProfileAsync("tourist"));
    }

    [Fact]
    public async Task GetUserProfileAsync_MapsMalformedJson()
    {
        var (client, _) = Create(_ => Json("not json"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserProfileAsync("tourist"));
    }

    [Fact]
    public async Task GetUserProfileAsync_MapsNetworkFailure()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("boom"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserProfileAsync("tourist"));
    }

    [Fact]
    public async Task GetUserProfileAsync_MapsTimeoutToExternalServiceUnavailable()
    {
        var (client, _) = Create(_ => throw new TaskCanceledException("timeout"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserProfileAsync("tourist"));
    }

    [Fact]
    public async Task GetUserProfileAsync_MapsResilienceTimeoutToExternalServiceUnavailable()
    {
        var (client, _) = Create(_ => throw new TimeoutRejectedException("attempt timeout"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserProfileAsync("tourist"));
    }

    [Fact]
    public async Task GetUserProfileAsync_HonorsCancellation()
    {
        var (client, _) = Create(_ => Json("{}"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetUserProfileAsync("tourist", cts.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("bad handle")]
    [InlineData("a/b")]
    [InlineData("a&handles=other")]
    [InlineData("a?b")]
    [InlineData("../x")]
    [InlineData("tourist\n")]
    [InlineData("this_handle_is_way_too_long_to_be_valid")]
    public async Task GetUserProfileAsync_RejectsInvalidHandle_BeforeSendingRequest(string handle)
    {
        var (client, handler) = Create(_ => Json("{}"));

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.GetUserProfileAsync(handle));
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task GetUserProfileAsync_SendsSingleHandlesParameter()
    {
        var (client, handler) = Create(_ => Json("""{"status":"OK","result":[{"handle":"a.b-c_d"}]}"""));

        await client.GetUserProfileAsync("a.b-c_d");

        var uri = handler.LastRequest!.RequestUri!;
        Assert.Equal("/api/user.info", uri.AbsolutePath);
        Assert.Equal("?handles=a.b-c_d", uri.Query);
    }

    // ---------- user.status ----------

    [Fact]
    public async Task GetUserSubmissionsAsync_ReturnsSubmissions_AndBuildsRange()
    {
        var (client, handler) = Create(_ => Json("""
            {"status":"OK","result":[{"id":1,"contestId":158,"problem":{"contestId":158,"index":"B","name":"Taxi"},"verdict":"OK","passedTestCount":10,"creationTimeSeconds":1700000000}]}
            """));

        var result = await client.GetUserSubmissionsAsync("tourist", 1, 50);

        Assert.Single(result);
        Assert.Equal("OK", result[0].Verdict);
        Assert.Equal("B", result[0].Problem.Index);
        var url = handler.LastRequest!.RequestUri!.ToString();
        Assert.Contains("from=1", url);
        Assert.Contains("count=50", url);
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_ReturnsEmpty_WhenNoSubmissions()
    {
        var (client, _) = Create(_ => Json("""{"status":"OK","result":[]}"""));

        Assert.Empty(await client.GetUserSubmissionsAsync("tourist", 1, 50));
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_ReturnsEmpty_WhenHandleNotFound()
    {
        var (client, _) = Create(_ => Json("""{"status":"FAILED","comment":"handle: User with handle nobody not found"}"""));

        Assert.Empty(await client.GetUserSubmissionsAsync("nobody", 1, 10));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task GetUserSubmissionsAsync_MapsOutage(HttpStatusCode code)
    {
        var (client, _) = Create(_ => Json("{}", code));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserSubmissionsAsync("tourist", 1, 10));
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_MapsMalformedJson()
    {
        var (client, _) = Create(_ => Json("not json"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserSubmissionsAsync("tourist", 1, 10));
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_MapsTimeout()
    {
        var (client, _) = Create(_ => throw new TaskCanceledException("timeout"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserSubmissionsAsync("tourist", 1, 10));
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_MapsResilienceTimeout()
    {
        var (client, _) = Create(_ => throw new TimeoutRejectedException("attempt timeout"));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => client.GetUserSubmissionsAsync("tourist", 1, 10));
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_HonorsCancellation()
    {
        var (client, _) = Create(_ => Json("{}"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetUserSubmissionsAsync("tourist", 1, 10, cts.Token));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 10001)]
    public async Task GetUserSubmissionsAsync_RejectsInvalidRange_BeforeSendingRequest(int from, int count)
    {
        var (client, handler) = Create(_ => Json("{}"));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetUserSubmissionsAsync("tourist", from, count));
        Assert.Null(handler.LastRequest);
    }

    [Theory]
    [InlineData("bad handle")]
    [InlineData("tourist\n")]
    public async Task GetUserSubmissionsAsync_RejectsInvalidHandle(string handle)
    {
        var (client, handler) = Create(_ => Json("{}"));

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.GetUserSubmissionsAsync(handle, 1, 10));
        Assert.Null(handler.LastRequest);
    }
}
