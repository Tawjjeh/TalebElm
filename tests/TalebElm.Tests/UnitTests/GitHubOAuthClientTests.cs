using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using TalebElm.Application.Options;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Services;

namespace TalebElm.Tests.UnitTests;

public class GitHubOAuthClientTests
{
    private const string SecretToken = "gho_super_secret_token_never_persist_or_log_987654";

    [Fact]
    public async Task ExchangeCodeForUserAsync_ExchangesCodeFetchesUserAndNeverLogsOrRetainsToken()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            requests.Add(req);
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsoluteUri == "https://github.com/login/oauth/access_token")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $$"""{"access_token":"{{SecretToken}}","token_type":"bearer","scope":"read:user"}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsoluteUri == "https://api.github.com/user")
            {
                Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
                Assert.Equal(SecretToken, req.Headers.Authorization?.Parameter);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"id":583231,"login":"octocat"}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        using var httpClient = new HttpClient(handler);
        var logger = new CapturingLogger<GitHubOAuthClient>();
        var client = new GitHubOAuthClient(
            httpClient,
            Microsoft.Extensions.Options.Options.Create(new GitHubOAuthOptions
            {
                ClientId = "client-id",
                ClientSecret = "client-secret",
                CallbackUri = "https://api.talebelm.test/api/auth/github/callback"
            }),
            logger);

        var user = await client.ExchangeCodeForUserAsync("valid-code");

        Assert.Equal(583231L, user.Id);
        Assert.Equal("octocat", user.Login);
        Assert.Equal(2, requests.Count);
        Assert.Null(httpClient.DefaultRequestHeaders.Authorization);
        Assert.DoesNotContain(logger.Entries, entry => entry.Contains(SecretToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExchangeCodeForUserAsync_BadVerificationCode_ThrowsValidationException()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"error":"bad_verification_code","error_description":"The code passed is incorrect or expired."}""",
                Encoding.UTF8,
                "application/json")
        }));

        using var httpClient = new HttpClient(handler);
        var client = new GitHubOAuthClient(
            httpClient,
            Microsoft.Extensions.Options.Options.Create(new GitHubOAuthOptions
            {
                ClientId = "client-id",
                ClientSecret = "client-secret"
            }));

        await Assert.ThrowsAsync<ValidationException>(() => client.ExchangeCodeForUserAsync("expired-code"));
    }

    [Fact]
    public async Task ExchangeCodeForUserAsync_GitHub5xxOrNetworkFailure_ThrowsExternalServiceUnavailable()
    {
        var handler500 = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));

        using var http500 = new HttpClient(handler500);
        var client500 = new GitHubOAuthClient(
            http500,
            Microsoft.Extensions.Options.Options.Create(new GitHubOAuthOptions
            {
                ClientId = "client-id",
                ClientSecret = "client-secret"
            }));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            client500.ExchangeCodeForUserAsync("code"));

        var handlerNetwork = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Simulated network outage"));

        using var httpNet = new HttpClient(handlerNetwork);
        var clientNet = new GitHubOAuthClient(
            httpNet,
            Microsoft.Extensions.Options.Options.Create(new GitHubOAuthOptions
            {
                ClientId = "client-id",
                ClientSecret = "client-secret"
            }));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            clientNet.ExchangeCodeForUserAsync("code"));
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add(formatter(state, exception));
    }
}
