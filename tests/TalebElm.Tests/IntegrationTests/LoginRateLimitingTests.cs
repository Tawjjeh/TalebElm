using System.Net;
using System.Net.Http.Json;
using System.Text;
using TalebElm.Api.RateLimiting;
using TalebElm.Application.DTOs.Requests;

namespace TalebElm.Tests.IntegrationTests;

public class LoginRateLimitingTests : IClassFixture<LoginRateLimitApiFactory>
{
    private const string WrongPassword = "WrongPassword123";

    private readonly LoginRateLimitApiFactory _factory;

    public LoginRateLimitingTests(LoginRateLimitApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_RepeatedFailedAttempts_Returns429WithRetryAfter()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-{Guid.NewGuid():N}@example.test";
        const string clientIp = "203.0.113.10";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, clientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendLoginAsync(client, email, clientIp);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.True(
            limited.Headers.RetryAfter!.Delta > TimeSpan.Zero,
            "The 429 response must include a positive Retry-After value.");
    }

    [Fact]
    public async Task Login_ExhaustedPartition_DoesNotBlockAnotherClientIp()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-ip-{Guid.NewGuid():N}@example.test";
        const string firstIp = "203.0.113.20";
        const string secondIp = "203.0.113.21";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, firstIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = await SendLoginAsync(client, email, firstIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        using var otherIp = await SendLoginAsync(client, email, secondIp);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherIp.StatusCode);
    }

    [Fact]
    public async Task Login_ExhaustedPartition_DoesNotBlockAnotherEmailFromSameClientIp()
    {
        using var client = _factory.CreateClient();
        var exhaustedEmail = $"rate-limit-email-a-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"rate-limit-email-b-{Guid.NewGuid():N}@example.test";
        const string clientIp = "203.0.113.22";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, exhaustedEmail, clientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = await SendLoginAsync(client, exhaustedEmail, clientIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        using var otherEmailResponse = await SendLoginAsync(client, otherEmail, clientIp);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherEmailResponse.StatusCode);
    }

    [Fact]
    public async Task Login_EmailMatchingIsCaseAndWhitespaceInsensitive()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-normalize-{Guid.NewGuid():N}@example.test";
        const string clientIp = "203.0.113.30";

        var variants = new[]
        {
            email,
            $"  {email.ToUpperInvariant()}  ",
            email,
            $" {email} "
        };

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, variants[attempt], clientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendLoginAsync(client, email.ToUpperInvariant(), clientIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Login_TrailingSlashPath_UsesSameEmailPartition()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-trailing-{Guid.NewGuid():N}@example.test";
        const string clientIp = "203.0.113.31";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(
                client,
                email,
                clientIp,
                path: "/api/auth/login/");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendLoginAsync(client, email, clientIp);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Login_Ipv4MappedIpv6Address_SharesIpv4Partition()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-mapped-{Guid.NewGuid():N}@example.test";
        const string ipv4 = "203.0.113.32";
        const string mappedIpv6 = "::ffff:203.0.113.32";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, mappedIpv6);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendLoginAsync(client, email, ipv4);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Login_OversizedBody_Returns413()
    {
        using var client = _factory.CreateClient();
        const string clientIp = "203.0.113.33";
        var oversizedBody = new string('x', 32 * 1024);

        using var response = await SendRawLoginAsync(client, clientIp, oversizedBody);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Login_OversizedEmailValues_UseBoundedEmptyPartition()
    {
        using var client = _factory.CreateClient();
        const string clientIp = "203.0.113.34";
        var oversizedEmailPrefix = new string('a', LoginRateLimitOptions.MaxAllowedEmailLength + 1);

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(
                client,
                $"{oversizedEmailPrefix}{attempt}@example.test",
                clientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendLoginAsync(
            client,
            $"{oversizedEmailPrefix}final@example.test",
            clientIp);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Login_MalformedJson_UsesEmptyEmailPartition()
    {
        using var client = _factory.CreateClient();
        const string clientIp = "203.0.113.35";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendRawLoginAsync(client, clientIp, "{ not-json");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await SendRawLoginAsync(client, clientIp, "{ still-not-json");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Login_ExhaustedPartition_DoesNotThrottleOtherEndpoints()
    {
        using var client = _factory.CreateClient();
        var email = $"rate-limit-scope-{Guid.NewGuid():N}@example.test";
        const string clientIp = "203.0.113.40";

        for (var attempt = 0; attempt < LoginRateLimitApiFactory.PermitLimit; attempt++)
        {
            using var response = await SendLoginAsync(client, email, clientIp);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var blocked = await SendLoginAsync(client, email, clientIp);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        using var healthRequest = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        healthRequest.Headers.Add(TestRemoteIpStartupFilter.RemoteIpHeaderName, clientIp);
        using var healthResponse = await client.SendAsync(healthRequest);
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);
    }

    private static Task<HttpResponseMessage> SendLoginAsync(
        HttpClient client,
        string email,
        string clientIp,
        string path = "/api/auth/login",
        string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new LoginRequestDTO(email, WrongPassword))
        };
        request.Headers.Add(TestRemoteIpStartupFilter.RemoteIpHeaderName, clientIp);
        if (forwardedFor is not null)
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendRawLoginAsync(
        HttpClient client,
        string clientIp,
        string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add(TestRemoteIpStartupFilter.RemoteIpHeaderName, clientIp);
        return client.SendAsync(request);
    }
}

public sealed class LoginRateLimitApiFactory : TalebElmApiFactory
{
    public const int PermitLimit = 3;

    public LoginRateLimitApiFactory()
        : base(PermitLimit)
    {
    }
}
