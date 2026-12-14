using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;
using TalebElm.Tests.Fakes;

namespace TalebElm.Tests.IntegrationTests;

public class CodeforcesHandleEndpointsTests
{
    [Fact]
    public async Task GenerateChallenge_Returns201WithTokenAndFifteenMinuteExpiry()
    {
        var codeforces = new FakeCodeforcesClient();
        using var factory = new CodeforcesApiFactory(codeforces);
        using var client = CreateStudentClient(factory);
        var beforeRequest = DateTimeOffset.UtcNow;

        var response = await client.PostAsJsonAsync(
            "/api/users/me/external-accounts/codeforces",
            new GenerateCodeforcesChallengeRequestDTO("tourist"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ExternalAccountResponse>();
        Assert.NotNull(payload);
        Assert.Equal("tourist", payload.Handle);
        Assert.Equal((int)AccountVerificationStatus.Pending, payload.VerificationStatus);
        Assert.StartsWith("taleb-elm-verify-", payload.VerificationToken);
        Assert.NotNull(payload.TokenExpiresAt);
        Assert.InRange(payload.TokenExpiresAt.Value, beforeRequest.AddMinutes(14), beforeRequest.AddMinutes(15).AddSeconds(2));
    }

    [Fact]
    public async Task VerifyHandleOwnership_WithMatchingProfileToken_Returns200AndPersistsVerification()
    {
        var codeforces = new FakeCodeforcesClient();
        using var factory = new CodeforcesApiFactory(codeforces);
        using var client = CreateStudentClient(factory);
        var challengeResponse = await client.PostAsJsonAsync(
            "/api/users/me/external-accounts/codeforces",
            new GenerateCodeforcesChallengeRequestDTO("tourist"));
        Assert.Equal(HttpStatusCode.Created, challengeResponse.StatusCode);
        var challenge = (await challengeResponse.Content.ReadFromJsonAsync<ExternalAccountResponse>())!;
        codeforces.WithProfile(new CodeforcesUser("tourist", challenge.VerificationToken, null, null, null));

        var response = await client.PostAsync("/api/users/me/external-accounts/codeforces/verify", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ExternalAccountResponse>();
        Assert.NotNull(payload);
        Assert.Equal((int)AccountVerificationStatus.Verified, payload.VerificationStatus);
        Assert.Null(payload.VerificationToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
            db.UserExternalAccounts,
            account => account.UserId == factory.StudentId && account.Platform == ExternalPlatform.Codeforces);
        Assert.Equal(AccountVerificationStatus.Verified, stored.Status);
        Assert.Null(stored.VerificationToken);
    }

    [Fact]
    public async Task GenerateChallenge_WhenHandleIsAlreadyVerified_Returns409()
    {
        var codeforces = new FakeCodeforcesClient();
        using var factory = new CodeforcesApiFactory(codeforces);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var otherUser = new User
            {
                Name = "Other learner",
                Email = $"other-{Guid.NewGuid():N}@test.invalid",
                PasswordHash = "test-hash"
            };
            db.Users.Add(otherUser);
            db.UserExternalAccounts.Add(new UserExternalAccount
            {
                UserId = otherUser.Id,
                Platform = ExternalPlatform.Codeforces,
                Handle = "tourist",
                Status = AccountVerificationStatus.Verified,
                VerifiedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        using var client = CreateStudentClient(factory);

        var response = await client.PostAsJsonAsync(
            "/api/users/me/external-accounts/codeforces",
            new GenerateCodeforcesChallengeRequestDTO("tourist"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task VerifyHandleOwnership_WithExpiredChallenge_Returns400()
    {
        var codeforces = new FakeCodeforcesClient();
        using var factory = new CodeforcesApiFactory(codeforces);
        await SeedPendingChallengeAsync(factory, DateTime.UtcNow.AddMinutes(-1));
        using var client = CreateStudentClient(factory);

        var response = await client.PostAsync("/api/users/me/external-accounts/codeforces/verify", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(codeforces.ProfileCalls);
    }

    [Fact]
    public async Task VerifyHandleOwnership_WhenCodeforcesIsUnavailable_Returns503WithoutDatabaseMutation()
    {
        var codeforces = new FakeCodeforcesClient().SimulateProfileOutage();
        using var factory = new CodeforcesApiFactory(codeforces);
        var token = await SeedPendingChallengeAsync(factory, DateTime.UtcNow.AddMinutes(15));
        using var client = CreateStudentClient(factory);

        var response = await client.PostAsync("/api/users/me/external-accounts/codeforces/verify", content: null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
            db.UserExternalAccounts,
            account => account.UserId == factory.StudentId && account.Platform == ExternalPlatform.Codeforces);
        Assert.Equal(AccountVerificationStatus.Pending, stored.Status);
        Assert.Equal(token, stored.VerificationToken);
        Assert.Null(stored.VerifiedAtUtc);
    }

    private static HttpClient CreateStudentClient(TalebElmApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.Create(userId: factory.StudentId));
        return client;
    }

    private static async Task<string> SeedPendingChallengeAsync(TalebElmApiFactory factory, DateTime expiresAtUtc)
    {
        const string token = "taleb-elm-verify-integration-token";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserExternalAccounts.Add(new UserExternalAccount
        {
            UserId = factory.StudentId,
            Platform = ExternalPlatform.Codeforces,
            Handle = "tourist",
            Status = AccountVerificationStatus.Pending,
            VerificationToken = token,
            TokenExpiresAtUtc = expiresAtUtc
        });
        await db.SaveChangesAsync();
        return token;
    }

    private sealed class CodeforcesApiFactory(FakeCodeforcesClient codeforces) : TalebElmApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICodeforcesClient>();
                services.AddSingleton<ICodeforcesClient>(codeforces);
            });
        }
    }
}
