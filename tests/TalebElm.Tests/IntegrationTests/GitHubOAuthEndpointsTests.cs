using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class GitHubOAuthEndpointsTests
{
    private sealed class GitHubOAuthApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;
        private readonly SqliteConnection _keepAlive;
        private readonly IGitHubOAuthClient _oauthClient;

        public GitHubOAuthApiFactory(IGitHubOAuthClient oauthClient)
        {
            _oauthClient = oauthClient;
            _connectionString =
                $"Data Source=file:talebelm-gh-oauth-{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keepAlive = new SqliteConnection(_connectionString);
            _keepAlive.Open();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:TalebElm", _connectionString);
            builder.UseSetting("Jwt:Key", TalebElmApiFactory.JwtKey);
            builder.UseSetting("Jwt:Issuer", TalebElmApiFactory.JwtIssuer);
            builder.UseSetting("Jwt:Audience", TalebElmApiFactory.JwtAudience);
            builder.UseSetting("Jwt:AccessTokenMinutes", "60");
            builder.UseSetting("Jwt:ClockSkewSeconds", "0");
            builder.UseSetting("GitHubOAuth:ClientId", "test-gh-client-id");
            builder.UseSetting("GitHubOAuth:ClientSecret", "test-gh-client-secret");
            builder.UseSetting("GitHubOAuth:CallbackUri", "https://api.talebelm.test/api/auth/github/callback");
            builder.UseSetting("GitHubOAuth:FrontendRedirectUri", "https://app.talebelm.test/profile?github=linked");
            builder.UseSetting("GitHubOAuth:StateSigningKey", "integration-test-oauth-state-key-0123456789");

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGitHubOAuthClient>();
                services.AddSingleton(_oauthClient);
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            var host = base.CreateHost(builder);
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
            return host;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                _keepAlive.Dispose();
        }
    }

    private static HttpClient CreateNoRedirectClient(
        GitHubOAuthApiFactory factory,
        Guid? userId = null,
        UserRole role = UserRole.Student)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        if (userId.HasValue)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.Create(userId: userId.Value, role: role));
        }

        return client;
    }

    private static async Task<Guid> SeedStudentAsync(GitHubOAuthApiFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Name = "OAuth Student",
            Email = email,
            PasswordHash = "not-a-real-hash",
            Role = UserRole.Student
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static string ExtractState(string authorizeUrl)
    {
        var uri = new Uri(authorizeUrl);
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "state")
                return Uri.UnescapeDataString(kv[1]);
        }

        throw new InvalidOperationException("No state parameter in authorizeUrl.");
    }

    [Fact]
    public async Task StartEndpoint_WithoutToken_Returns401()
    {
        var fake = new FakeGitHubOAuthClient(_ => Task.FromResult(new GitHubUser(1, "nobody")));
        using var factory = new GitHubOAuthApiFactory(fake);
        using var client = CreateNoRedirectClient(factory);

        var response = await client.PostAsync("/api/users/me/external-accounts/github/start", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StartAndCallback_LinksImmutableNumericIdRedirectsAndRejectsReusedState()
    {
        var fake = new FakeGitHubOAuthClient(code =>
        {
            Assert.Equal("gh-auth-code-1", code);
            return Task.FromResult(new GitHubUser(424242L, "taleb-learner"));
        });

        using var factory = new GitHubOAuthApiFactory(fake);
        var studentId = await SeedStudentAsync(factory, "gh-happy@example.test");
        using var studentClient = CreateNoRedirectClient(factory, studentId);
        using var anonymousClient = CreateNoRedirectClient(factory);

        // 1. Authenticated Student initiates OAuth flow
        var startResponse = await studentClient.PostAsync("/api/users/me/external-accounts/github/start", null);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var startPayload = await startResponse.Content.ReadFromJsonAsync<GitHubOAuthStartResponse>();
        Assert.NotNull(startPayload);
        Assert.Contains("client_id=test-gh-client-id", startPayload.AuthorizeUrl);

        var state = ExtractState(startPayload.AuthorizeUrl);

        // 2. Anonymous callback validates state, links numeric ID, and redirects to frontend
        var callbackResponse = await anonymousClient.GetAsync(
            $"/api/auth/github/callback?code=gh-auth-code-1&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callbackResponse.StatusCode);
        Assert.Equal("https://app.talebelm.test/profile?github=linked", callbackResponse.Headers.Location?.ToString());

        // 3. Verify database persistence: numeric ID + handle + Verified status, no stored token
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var linked = await db.UserExternalAccounts.SingleOrDefaultAsync(
                a => a.UserId == studentId && a.Platform == ExternalPlatform.GitHub);

            Assert.NotNull(linked);
            Assert.Equal("424242", linked.ExternalNumericId);
            Assert.Equal("taleb-learner", linked.Handle);
            Assert.Equal(AccountVerificationStatus.Verified, linked.Status);
            Assert.NotNull(linked.VerifiedAtUtc);
            Assert.Null(linked.VerificationToken);
            Assert.Null(linked.TokenExpiresAtUtc);
        }

        // 4. Reusing the same state returns 400 Bad Request
        var replayResponse = await anonymousClient.GetAsync(
            $"/api/auth/github/callback?code=gh-auth-code-1&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.BadRequest, replayResponse.StatusCode);
    }

    [Fact]
    public async Task Callback_MissingOrInvalidState_Returns400()
    {
        var fake = new FakeGitHubOAuthClient(_ => Task.FromResult(new GitHubUser(1, "unused")));
        using var factory = new GitHubOAuthApiFactory(fake);
        using var anonymousClient = CreateNoRedirectClient(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonymousClient.GetAsync("/api/auth/github/callback?code=abc")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymousClient.GetAsync("/api/auth/github/callback?code=abc&state=tampered.sig")).StatusCode);
    }

    [Fact]
    public async Task Callback_DuplicateExternalNumericId_Returns409()
    {
        var fake = new FakeGitHubOAuthClient(_ => Task.FromResult(new GitHubUser(777888L, "shared-gh")));
        using var factory = new GitHubOAuthApiFactory(fake);
        var userA = await SeedStudentAsync(factory, "gh-a@example.test");
        var userB = await SeedStudentAsync(factory, "gh-b@example.test");

        using var clientA = CreateNoRedirectClient(factory, userA);
        using var clientB = CreateNoRedirectClient(factory, userB);
        using var anonymousClient = CreateNoRedirectClient(factory);

        var stateA = ExtractState((await (await clientA.PostAsync("/api/users/me/external-accounts/github/start", null))
            .Content.ReadFromJsonAsync<GitHubOAuthStartResponse>())!.AuthorizeUrl);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymousClient.GetAsync(
            $"/api/auth/github/callback?code=c1&state={Uri.EscapeDataString(stateA)}")).StatusCode);

        var stateB = ExtractState((await (await clientB.PostAsync("/api/users/me/external-accounts/github/start", null))
            .Content.ReadFromJsonAsync<GitHubOAuthStartResponse>())!.AuthorizeUrl);
        var conflictResponse = await anonymousClient.GetAsync(
            $"/api/auth/github/callback?code=c2&state={Uri.EscapeDataString(stateB)}");

        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);
    }

    [Fact]
    public async Task Callback_WhenGitHubUnavailable_Returns503AndWritesNothing()
    {
        var fake = new FakeGitHubOAuthClient(_ =>
            throw new ExternalServiceUnavailableException("GitHub OAuth unavailable"));
        using var factory = new GitHubOAuthApiFactory(fake);
        var studentId = await SeedStudentAsync(factory, "gh-503@example.test");

        using var studentClient = CreateNoRedirectClient(factory, studentId);
        using var anonymousClient = CreateNoRedirectClient(factory);

        var startPayload = await (await studentClient.PostAsync("/api/users/me/external-accounts/github/start", null))
            .Content.ReadFromJsonAsync<GitHubOAuthStartResponse>();
        var state = ExtractState(startPayload!.AuthorizeUrl);

        var callbackResponse = await anonymousClient.GetAsync(
            $"/api/auth/github/callback?code=outage-code&state={Uri.EscapeDataString(state)}");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, callbackResponse.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Null(await db.UserExternalAccounts.FirstOrDefaultAsync(
            a => a.UserId == studentId && a.Platform == ExternalPlatform.GitHub));
    }

    private sealed class FakeGitHubOAuthClient(Func<string, Task<GitHubUser>> handler) : IGitHubOAuthClient
    {
        public Task<GitHubUser> ExchangeCodeForUserAsync(string code, CancellationToken ct = default)
            => handler(code);
    }
}
