using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Fakes;
using TalebElm.Tests.Infrastructure;
using FakeCodeforcesClient = TalebElm.Tests.Fakes.FakeCodeforcesClient;

namespace TalebElm.Tests.UnitTests;

public class CodeforcesHandleOwnershipServiceTests : SqliteTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task VerifyHandleOwnershipAsync_TokenInFirstName_VerifiesAndConsumesChallenge()
    {
        const string token = "taleb-elm-verify-test-token";
        var (user, account) = await CreatePendingAccountAsync(token, Now.AddMinutes(15).UtcDateTime);
        var client = new FakeCodeforcesClient()
            .WithProfile(new CodeforcesUser(account.Handle, token, null, null, null));
        var service = new CodeforcesChallengeService(
            new UnitOfWork(DbContext), client, new FixedTimeProvider(Now));

        var response = await service.VerifyHandleOwnershipAsync(user.Id);

        Assert.Equal((int)AccountVerificationStatus.Verified, response.VerificationStatus);
        Assert.Null(response.VerificationToken);
        Assert.Null(response.TokenExpiresAt);
        Assert.Equal(Now, response.VerifiedAt);
        Assert.Equal([account.Handle], client.ProfileCalls);

        var stored = await DbContext.UserExternalAccounts.FindAsync(account.Id);
        Assert.NotNull(stored);
        Assert.Equal(AccountVerificationStatus.Verified, stored.Status);
        Assert.Null(stored.VerificationToken);
        Assert.Null(stored.TokenExpiresAtUtc);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_ExpiredChallenge_ReturnsBadRequestWithoutCallingCodeforces()
    {
        const string token = "expired-token";
        var (user, account) = await CreatePendingAccountAsync(token, Now.AddSeconds(-1).UtcDateTime);
        var client = new FakeCodeforcesClient();
        var service = new CodeforcesChallengeService(
            new UnitOfWork(DbContext), client, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<ValidationException>(
            () => service.VerifyHandleOwnershipAsync(user.Id));

        Assert.Empty(client.ProfileCalls);
        Assert.Equal(AccountVerificationStatus.Pending, account.Status);
        Assert.Equal(token, account.VerificationToken);
        DbContext.ChangeTracker.Clear();
        var stored = await DbContext.UserExternalAccounts.FindAsync(account.Id);
        Assert.NotNull(stored);
        Assert.Equal(AccountVerificationStatus.Pending, stored.Status);
        Assert.Equal(token, stored.VerificationToken);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_CodeforcesOutage_LeavesAccountUnchanged()
    {
        const string token = "pending-token";
        var (user, account) = await CreatePendingAccountAsync(token, Now.AddMinutes(15).UtcDateTime);
        var client = new FakeCodeforcesClient().SimulateProfileOutage();
        var service = new CodeforcesChallengeService(
            new UnitOfWork(DbContext), client, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(
            () => service.VerifyHandleOwnershipAsync(user.Id));

        DbContext.ChangeTracker.Clear();
        var stored = await DbContext.UserExternalAccounts.FindAsync(account.Id);
        Assert.NotNull(stored);
        Assert.Equal(AccountVerificationStatus.Pending, stored.Status);
        Assert.Equal(token, stored.VerificationToken);
        Assert.Null(stored.VerifiedAtUtc);
    }

    private async Task<(User User, UserExternalAccount Account)> CreatePendingAccountAsync(
        string token,
        DateTime expiresAtUtc)
    {
        var user = new User
        {
            Name = "Codeforces learner",
            Email = $"cf-{Guid.NewGuid():N}@test.invalid",
            PasswordHash = "test-hash"
        };
        var account = new UserExternalAccount
        {
            UserId = user.Id,
            Platform = ExternalPlatform.Codeforces,
            Handle = "tourist",
            Status = AccountVerificationStatus.Pending,
            VerificationToken = token,
            TokenExpiresAtUtc = expiresAtUtc
        };
        DbContext.AddRange(user, account);
        await SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        return (user, account);
    }
}
