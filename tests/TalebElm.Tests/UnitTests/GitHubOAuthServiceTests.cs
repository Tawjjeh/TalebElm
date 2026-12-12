using Microsoft.EntityFrameworkCore;
using Moq;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class GitHubOAuthServiceTests : SqliteTestBase
{
    private static readonly DateTimeOffset FixedUtc = new(2026, 12, 12, 10, 30, 0, TimeSpan.Zero);

    private static GitHubOAuthOptions DefaultOptions() => new()
    {
        ClientId = "gh-client-id",
        ClientSecret = "gh-client-secret",
        CallbackUri = "https://api.talebelm.test/api/auth/github/callback",
        FrontendRedirectUri = "https://app.talebelm.test/settings?github=linked",
        StateSigningKey = "unit-test-state-signing-key-0123456789"
    };

    private async Task<User> SeedUserAsync(string email)
    {
        var user = new User
        {
            Name = "Learner",
            Email = email,
            PasswordHash = "hash",
            Role = UserRole.Student
        };
        DbContext.Users.Add(user);
        await SaveChangesAsync();
        ClearTracker();
        return user;
    }

    private static string ExtractStateFromAuthorizeUrl(string authorizeUrl)
    {
        var uri = new Uri(authorizeUrl);
        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in query)
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "state")
                return Uri.UnescapeDataString(kv[1]);
        }

        throw new InvalidOperationException("No state query parameter found.");
    }

    [Fact]
    public async Task StartAndCallback_PersistsNumericIdAndHandleWithoutTokenAndRejectsReplay()
    {
        var user = await SeedUserAsync("gh1@example.test");
        var options = Microsoft.Extensions.Options.Options.Create(DefaultOptions());
        var clock = new FixedTimeProvider(FixedUtc);
        var stateStore = new GitHubOAuthStateStore(options, clock);
        var oauthClient = new Mock<IGitHubOAuthClient>();
        oauthClient
            .Setup(c => c.ExchangeCodeForUserAsync("oauth-code-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubUser(583231L, "octocat"));

        var service = new GitHubOAuthService(new UnitOfWork(DbContext), stateStore, oauthClient.Object, options, clock);

        var start = await service.StartAsync(user.Id);
        Assert.Contains("client_id=gh-client-id", start.AuthorizeUrl);
        Assert.Contains("scope=read%3Auser", start.AuthorizeUrl);

        var state = ExtractStateFromAuthorizeUrl(start.AuthorizeUrl);
        var redirectUrl = await service.CompleteCallbackAsync("oauth-code-123", state);

        Assert.Equal("https://app.talebelm.test/settings?github=linked", redirectUrl);

        await using var verifyContext = CreateContext();
        var account = await verifyContext.UserExternalAccounts.SingleAsync(a => a.UserId == user.Id);
        Assert.Equal(ExternalPlatform.GitHub, account.Platform);
        Assert.Equal("583231", account.ExternalNumericId);
        Assert.Equal("octocat", account.Handle);
        Assert.Equal(AccountVerificationStatus.Verified, account.Status);
        Assert.Equal(FixedUtc.UtcDateTime, account.VerifiedAtUtc);
        Assert.Null(account.VerificationToken);
        Assert.Null(account.TokenExpiresAtUtc);

        // Replaying the same state must fail with 400 (ValidationException).
        await Assert.ThrowsAsync<ValidationException>(() => service.CompleteCallbackAsync("oauth-code-123", state));
    }

    [Fact]
    public async Task CompleteCallback_WhenExternalNumericIdAlreadyLinkedToAnotherUser_ThrowsConflict()
    {
        var userA = await SeedUserAsync("userA@example.test");
        var userB = await SeedUserAsync("userB@example.test");

        DbContext.UserExternalAccounts.Add(new UserExternalAccount
        {
            UserId = userA.Id,
            Platform = ExternalPlatform.GitHub,
            ExternalNumericId = "999999",
            Handle = "existing-owner",
            Status = AccountVerificationStatus.Verified,
            VerifiedAtUtc = FixedUtc.UtcDateTime
        });
        await SaveChangesAsync();
        ClearTracker();

        var options = Microsoft.Extensions.Options.Options.Create(DefaultOptions());
        var stateStore = new GitHubOAuthStateStore(options, new FixedTimeProvider(FixedUtc));
        var oauthClient = new Mock<IGitHubOAuthClient>();
        oauthClient
            .Setup(c => c.ExchangeCodeForUserAsync("code-b", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubUser(999999L, "renamed-handle"));

        var service = new GitHubOAuthService(new UnitOfWork(DbContext), stateStore, oauthClient.Object, options);

        var start = await service.StartAsync(userB.Id);
        var state = ExtractStateFromAuthorizeUrl(start.AuthorizeUrl);

        await Assert.ThrowsAsync<ConflictException>(() => service.CompleteCallbackAsync("code-b", state));

        await using var verifyContext = CreateContext();
        Assert.Null(await verifyContext.UserExternalAccounts.FirstOrDefaultAsync(a => a.UserId == userB.Id));
    }

    [Fact]
    public async Task CompleteCallback_WhenGitHubFails_ThrowsExternalServiceUnavailableWithoutPersistingAnything()
    {
        var user = await SeedUserAsync("outage@example.test");
        var options = Microsoft.Extensions.Options.Options.Create(DefaultOptions());
        var stateStore = new GitHubOAuthStateStore(options, new FixedTimeProvider(FixedUtc));
        var oauthClient = new Mock<IGitHubOAuthClient>();
        oauthClient
            .Setup(c => c.ExchangeCodeForUserAsync("code-outage", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceUnavailableException("GitHub down"));

        var service = new GitHubOAuthService(new UnitOfWork(DbContext), stateStore, oauthClient.Object, options);

        var start = await service.StartAsync(user.Id);
        var state = ExtractStateFromAuthorizeUrl(start.AuthorizeUrl);

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            service.CompleteCallbackAsync("code-outage", state));

        await using var verifyContext = CreateContext();
        Assert.Empty(await verifyContext.UserExternalAccounts.Where(a => a.UserId == user.Id).ToListAsync());
    }
}
