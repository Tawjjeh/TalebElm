using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using TalebElm.Application.DTOs.Requests;

namespace TalebElm.Tests.IntegrationTests;

public class LoginRateLimitingTrustedProxyTests
    : IClassFixture<TrustedProxyLoginRateLimitApiFactory>
{
    private const string WrongPassword = "WrongPassword123";
    private const string ProxyIp = "127.0.0.1";

    private readonly TrustedProxyLoginRateLimitApiFactory _factory;

    public LoginRateLimitingTrustedProxyTests(TrustedProxyLoginRateLimitApiFactory factory)
        => _factory = factory;

    [Fact]
    public async Task Login_TrustedForwardedIp_UsesForwardedClientPartition()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-trusted-{Guid.NewGuid():N}@example.test";
        const string firstClientIp = "203.0.113.60";
        const string secondClientIp = "203.0.113.61";

        for (var attempt = 0; attempt < TrustedProxyLoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, firstClientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = await SendLoginAsync(client, email, firstClientIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        using var otherClient = await SendLoginAsync(client, email, secondClientIp);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherClient.StatusCode);
    }

    private static Task<HttpResponseMessage> SendLoginAsync(
        HttpClient client,
        string email,
        string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequestDTO(email, WrongPassword))
        };
        request.Headers.Add(TestRemoteIpStartupFilter.RemoteIpHeaderName, ProxyIp);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }
}

public class LoginRateLimitingUntrustedProxyTests
    : IClassFixture<UntrustedProxyLoginRateLimitApiFactory>
{
    private const string WrongPassword = "WrongPassword123";
    private const string ProxyIp = "127.0.0.1";

    private readonly UntrustedProxyLoginRateLimitApiFactory _factory;

    public LoginRateLimitingUntrustedProxyTests(UntrustedProxyLoginRateLimitApiFactory factory)
        => _factory = factory;

    [Fact]
    public async Task Login_ForwardedHeadersFromUnknownProxy_AreIgnored()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-untrusted-{Guid.NewGuid():N}@example.test";
        const string firstForwardedIp = "203.0.113.62";
        const string secondForwardedIp = "203.0.113.63";

        for (var attempt = 0; attempt < UntrustedProxyLoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, firstForwardedIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = await SendLoginAsync(client, email, secondForwardedIp);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    private static Task<HttpResponseMessage> SendLoginAsync(
        HttpClient client,
        string email,
        string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequestDTO(email, WrongPassword))
        };
        request.Headers.Add(TestRemoteIpStartupFilter.RemoteIpHeaderName, ProxyIp);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }
}

public sealed class TrustedProxyLoginRateLimitApiFactory : TalebElmApiFactory
{
    public const int PermitLimit = 3;

    public TrustedProxyLoginRateLimitApiFactory()
        : base(PermitLimit)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("TrustedProxies:Enabled", "true");
        builder.UseSetting("TrustedProxies:KnownProxies:0", "127.0.0.1");
    }
}

public sealed class UntrustedProxyLoginRateLimitApiFactory : TalebElmApiFactory
{
    public const int PermitLimit = 3;

    public UntrustedProxyLoginRateLimitApiFactory()
        : base(PermitLimit)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("TrustedProxies:Enabled", "true");
        builder.UseSetting("TrustedProxies:KnownProxies:0", "10.0.0.1");
    }
}
