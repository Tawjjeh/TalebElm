using Moq;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using TalebElm.Tests.Infrastructure;
using TalebElm.Application.DTOs.External;

namespace TalebElm.Tests.UnitTests;

public class CodeforcesChallengeServiceTests
{
    private const string TokenPrefix = "taleb-elm-verify-";
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public Mock<IUnitOfWork> Uow { get; } = new();
        public Mock<IUserRepository> Users { get; } = new();
        public Mock<IUserExternalAccountRepository> Accounts { get; } = new();
        public List<UserExternalAccount> Added { get; } = new();
        public FakeCodeforcesClient Codeforces { get; } = new();
        public CodeforcesChallengeService Service { get; }

        public Fixture(TimeProvider? timeProvider = null)
        {
            Users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) => new User
                {
                    Id = id,
                    Name = "Test",
                    Email = $"{id}@test.com",
                    PasswordHash = "hash"
                });

            Accounts.Setup(r => r.GetVerifiedByPlatformAndHandleAsync(
                    It.IsAny<ExternalPlatform>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((UserExternalAccount?)null);

            Accounts.Setup(r => r.GetByUserAndPlatformAsync(
                    It.IsAny<Guid>(), It.IsAny<ExternalPlatform>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((UserExternalAccount?)null);

            Accounts.Setup(r => r.AddAsync(It.IsAny<UserExternalAccount>(), It.IsAny<CancellationToken>()))
                .Callback<UserExternalAccount, CancellationToken>((account, _) => Added.Add(account))
                .Returns(Task.CompletedTask);

            Uow.Setup(u => u.Users).Returns(Users.Object);
            Uow.Setup(u => u.UserExternalAccounts).Returns(Accounts.Object);
            Uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            Service = new CodeforcesChallengeService(Uow.Object, Codeforces, timeProvider);
        }
    }

    [Fact]
    public async Task GenerateChallengeAsync_NullHandle_ThrowsValidationException()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GenerateChallengeAsync_BlankHandle_ThrowsValidationException(string handle)
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), handle));
    }

    [Fact]
    public async Task GenerateChallengeAsync_HandleLongerThan24_ThrowsValidationException()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), new string('a', 25)));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("a")]
    public async Task GenerateChallengeAsync_HandleShorterThan3_ThrowsValidationException(string handle)
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), handle));
    }

    [Theory]
    [InlineData("bad handle")]
    [InlineData("abc/def")]
    [InlineData("abc@def")]
    public async Task GenerateChallengeAsync_HandleWithInvalidCharacters_ThrowsValidationException(string handle)
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), handle));
    }

    [Fact]
    public async Task GenerateChallengeAsync_HandleWithDotAndHyphen_Accepted()
    {
        var fixture = new Fixture();

        var response = await fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "a.b-c_d");

        Assert.Equal("a.b-c_d", response.Handle);
    }

    [Fact]
    public async Task GenerateChallengeAsync_HandleOfExactly24_Accepted()
    {
        var handle = new string('a', 24);
        var fixture = new Fixture();

        var response = await fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), handle);

        Assert.Equal(handle, response.Handle);
    }

    [Fact]
    public async Task GenerateChallengeAsync_TrimsHandleBeforePersistenceAndQueries()
    {
        var fixture = new Fixture();

        var response = await fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "  tourist  ");

        Assert.Equal("tourist", response.Handle);
        Assert.Equal("tourist", Assert.Single(fixture.Added).Handle);
        fixture.Accounts.Verify(r => r.GetVerifiedByPlatformAndHandleAsync(
            ExternalPlatform.Codeforces, "tourist", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateChallengeAsync_PreservesHandleCasing()
    {
        var fixture = new Fixture();

        var response = await fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "ToUrIsT");

        Assert.Equal("ToUrIsT", response.Handle);
        fixture.Accounts.Verify(r => r.GetVerifiedByPlatformAndHandleAsync(
            ExternalPlatform.Codeforces, "ToUrIsT", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateChallengeAsync_CreatesPendingAccountWithFifteenMinuteExpiry()
    {
        var fixture = new Fixture(new FixedTimeProvider(Now));
        var userId = Guid.NewGuid();

        var response = await fixture.Service.GenerateChallengeAsync(userId, "tourist");

        Assert.Equal((int)ExternalPlatform.Codeforces, response.Platform);
        Assert.Equal((int)AccountVerificationStatus.Pending, response.VerificationStatus);
        Assert.Equal(Now.AddMinutes(15), response.TokenExpiresAt);
        Assert.Null(response.VerifiedAt);
        Assert.Equal(userId, Assert.Single(fixture.Added).UserId);
    }

    [Fact]
    public async Task GenerateChallengeAsync_TokenHasPrefixAndSixteenEncodedBytes()
    {
        var fixture = new Fixture();

        var response = await fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "tourist");

        Assert.NotNull(response.VerificationToken);
        Assert.StartsWith(TokenPrefix, response.VerificationToken!);
        var randomPart = response.VerificationToken![TokenPrefix.Length..];
        Assert.Equal(32, randomPart.Length);
        Assert.Equal(16, Convert.FromHexString(randomPart).Length);
    }

    [Fact]
    public async Task GenerateChallengeAsync_ConsecutiveCallsProduceDifferentTokens()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();

        var first = await fixture.Service.GenerateChallengeAsync(userId, "tourist");
        var second = await fixture.Service.GenerateChallengeAsync(userId, "tourist");

        Assert.NotEqual(first.VerificationToken, second.VerificationToken);
    }

    [Fact]
    public async Task GenerateChallengeAsync_ThousandCallsProduceUniqueTokens()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();
        var tokens = new HashSet<string>();

        for (var i = 0; i < 1000; i++)
        {
            var response = await fixture.Service.GenerateChallengeAsync(userId, $"handle{i}");
            Assert.True(tokens.Add(response.VerificationToken!));
        }

        Assert.Equal(1000, tokens.Count);
    }

    [Fact]
    public async Task GenerateChallengeAsync_OtherUsersVerifiedHandle_ThrowsConflictWithoutWrites()
    {
        var fixture = new Fixture();
        var verified = new UserExternalAccount
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Platform = ExternalPlatform.Codeforces,
            Handle = "tourist",
            Status = AccountVerificationStatus.Verified
        };
        fixture.Accounts.Setup(r => r.GetVerifiedByPlatformAndHandleAsync(
                ExternalPlatform.Codeforces, "tourist", It.IsAny<CancellationToken>()))
            .ReturnsAsync(verified);

        await Assert.ThrowsAsync<ConflictException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "tourist"));

        fixture.Accounts.Verify(r => r.AddAsync(It.IsAny<UserExternalAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GenerateChallengeAsync_UserWithVerifiedCodeforces_ThrowsConflictWithoutWrites()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();
        var verified = new UserExternalAccount
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Platform = ExternalPlatform.Codeforces,
            Handle = "old_handle",
            Status = AccountVerificationStatus.Verified
        };
        fixture.Accounts.Setup(r => r.GetByUserAndPlatformAsync(
                userId, ExternalPlatform.Codeforces, It.IsAny<CancellationToken>()))
            .ReturnsAsync(verified);

        await Assert.ThrowsAsync<ConflictException>(
            () => fixture.Service.GenerateChallengeAsync(userId, "new_handle"));

        fixture.Accounts.Verify(r => r.AddAsync(It.IsAny<UserExternalAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GenerateChallengeAsync_UnknownUser_ThrowsNotFoundBeforeQueries()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();
        fixture.Users.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<NotFoundException>(
            () => fixture.Service.GenerateChallengeAsync(userId, "tourist"));

        fixture.Accounts.Verify(r => r.GetVerifiedByPlatformAndHandleAsync(
            It.IsAny<ExternalPlatform>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GenerateChallengeAsync_CancelledToken_StopsBeforeWrites()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        fixture.Users.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
            .Returns((Guid _, CancellationToken ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult<User?>(new User { Id = userId, Name = "Test", Email = "u@test.com", PasswordHash = "hash" });
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => fixture.Service.GenerateChallengeAsync(userId, "tourist", cts.Token));

        fixture.Accounts.Verify(r => r.AddAsync(It.IsAny<UserExternalAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GenerateChallengeAsync_ForwardsTokenToEveryAsyncCall()
    {
        var fixture = new Fixture();
        var userId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;

        await fixture.Service.GenerateChallengeAsync(userId, "tourist", ct);

        fixture.Users.Verify(r => r.GetByIdAsync(userId, ct), Times.Once);
        fixture.Accounts.Verify(r => r.GetVerifiedByPlatformAndHandleAsync(
            ExternalPlatform.Codeforces, "tourist", ct), Times.Once);
        fixture.Accounts.Verify(r => r.GetByUserAndPlatformAsync(
            userId, ExternalPlatform.Codeforces, ct), Times.Once);
        fixture.Accounts.Verify(r => r.AddAsync(It.IsAny<UserExternalAccount>(), ct), Times.Once);
        fixture.Uow.Verify(u => u.SaveChangesAsync(ct), Times.Once);
    }

    [Fact]
    public async Task GenerateChallengeAsync_SaveFailurePropagatesWithoutTranslation()
    {
        var fixture = new Fixture();
        fixture.Uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("save failed"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.GenerateChallengeAsync(Guid.NewGuid(), "tourist"));

        Assert.Equal("save failed", exception.Message);
    }

    // ---------- VerifyHandleOwnershipAsync ----------

    private const string ChallengeToken = "taleb-elm-verify-0123456789abcdef0123456789abcdef";
    private static readonly DateTime NowUtc = Now.UtcDateTime;

    private static Fixture CreateVerifyFixture() => new(new FixedTimeProvider(Now));

    private static UserExternalAccount PendingAccount(
        Guid userId,
        string? token = ChallengeToken,
        DateTime? expiresAtUtc = null,
        AccountVerificationStatus status = AccountVerificationStatus.Pending)
        => new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Platform = ExternalPlatform.Codeforces,
            Handle = "tourist",
            Status = status,
            VerificationToken = token,
            TokenExpiresAtUtc = expiresAtUtc ?? NowUtc.AddMinutes(10)
        };

    private static void GivenAccount(Fixture fixture, UserExternalAccount account)
        => fixture.Accounts
            .Setup(r => r.GetByUserAndPlatformAsync(account.UserId, ExternalPlatform.Codeforces, It.IsAny<CancellationToken>()))
            .ReturnsAsync(account);

    private static CodeforcesUser Profile(string? firstName = null, string? organization = null)
        => new("tourist", firstName, organization, null, null);

    private static void AssertNothingSaved(Fixture fixture)
        => fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task VerifyHandleOwnershipAsync_TokenInFirstName_VerifiesAccount()
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId);
        GivenAccount(fixture, account);
        fixture.Codeforces.Profile = Profile(firstName: ChallengeToken);

        var response = await fixture.Service.VerifyHandleOwnershipAsync(userId);

        Assert.Equal(AccountVerificationStatus.Verified, account.Status);
        Assert.Equal(NowUtc, account.VerifiedAtUtc);
        Assert.Null(account.VerificationToken);
        Assert.Null(account.TokenExpiresAtUtc);
        Assert.Equal((int)AccountVerificationStatus.Verified, response.VerificationStatus);
        Assert.Null(response.VerificationToken);
        Assert.Null(response.TokenExpiresAt);
        Assert.Equal(Now, response.VerifiedAt);
        Assert.Equal("tourist", fixture.Codeforces.LastHandle);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_TokenInOrganization_VerifiesAccount()
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId);
        GivenAccount(fixture, account);
        fixture.Codeforces.Profile = Profile(firstName: "Tourist", organization: $"ITMO {ChallengeToken} University");

        await fixture.Service.VerifyHandleOwnershipAsync(userId);

        Assert.Equal(AccountVerificationStatus.Verified, account.Status);
        fixture.Uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_TokenMismatch_ThrowsValidationAndKeepsToken()
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId);
        GivenAccount(fixture, account);
        fixture.Codeforces.Profile = Profile(firstName: "Tourist", organization: "ITMO");

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(AccountVerificationStatus.Pending, account.Status);
        Assert.Equal(ChallengeToken, account.VerificationToken);
        Assert.NotNull(account.TokenExpiresAtUtc);
        Assert.Null(account.VerifiedAtUtc);
        Assert.Equal(1, fixture.Codeforces.ProfileCallCount);
        AssertNothingSaved(fixture);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_HandleNotFoundOnCodeforces_ThrowsValidation()
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId);
        GivenAccount(fixture, account);
        fixture.Codeforces.Profile = null;

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(AccountVerificationStatus.Pending, account.Status);
        AssertNothingSaved(fixture);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task VerifyHandleOwnershipAsync_ExpiredToken_ThrowsValidationWithoutCallingCodeforces(int minutesFromNow)
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        GivenAccount(fixture, PendingAccount(userId, expiresAtUtc: NowUtc.AddMinutes(minutesFromNow)));
        fixture.Codeforces.Profile = Profile(firstName: ChallengeToken);

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(0, fixture.Codeforces.ProfileCallCount);
        AssertNothingSaved(fixture);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_MissingAccount_ThrowsNotFoundWithoutCallingCodeforces()
    {
        var fixture = CreateVerifyFixture();

        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Service.VerifyHandleOwnershipAsync(Guid.NewGuid()));

        Assert.Equal(0, fixture.Codeforces.ProfileCallCount);
        AssertNothingSaved(fixture);
    }

    [Fact]
    public async Task VerifyHandleOwnershipAsync_CodeforcesUnavailable_PropagatesAndWritesNothing()
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId);
        GivenAccount(fixture, account);
        fixture.Codeforces.ProfileException = new ExternalServiceUnavailableException("Codeforces is down.");

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(
            () => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(AccountVerificationStatus.Pending, account.Status);
        Assert.Equal(ChallengeToken, account.VerificationToken);
        Assert.NotNull(account.TokenExpiresAtUtc);
        Assert.Null(account.VerifiedAtUtc);
        AssertNothingSaved(fixture);
    }

    [Theory]
    [InlineData(AccountVerificationStatus.Verified)]
    [InlineData(AccountVerificationStatus.Expired)]
    public async Task VerifyHandleOwnershipAsync_NotPending_ThrowsConflictWithoutCallingCodeforces(
        AccountVerificationStatus status)
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        GivenAccount(fixture, PendingAccount(userId, status: status));
        fixture.Codeforces.Profile = Profile(firstName: ChallengeToken);

        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(0, fixture.Codeforces.ProfileCallCount);
        AssertNothingSaved(fixture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task VerifyHandleOwnershipAsync_EmptyToken_NeverVerifies(string? token)
    {
        var fixture = CreateVerifyFixture();
        var userId = Guid.NewGuid();
        var account = PendingAccount(userId, token: token);
        GivenAccount(fixture, account);
        fixture.Codeforces.Profile = Profile(firstName: "Tourist", organization: "ITMO");

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.VerifyHandleOwnershipAsync(userId));

        Assert.Equal(AccountVerificationStatus.Pending, account.Status);
        AssertNothingSaved(fixture);
    }
}
