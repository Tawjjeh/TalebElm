using Microsoft.EntityFrameworkCore;
using TalebElm.Api.Authentication;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Authentication;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class AuthServiceTests : SqliteTestBase
{
    private static readonly DateTimeOffset FixedUtc = new(2026, 12, 12, 14, 0, 0, TimeSpan.Zero);

    private AuthService CreateService(IPasswordHasher? passwordHasher = null)
    {
        var clock = new FixedTimeProvider(FixedUtc);
        var jwtOptions = Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Key = "UnitTestOnlySecretKey1234567890123456",
            Issuer = "TalebElm.Tests",
            Audience = "TalebElm.Tests.Api",
            AccessTokenMinutes = 60,
            ClockSkewSeconds = 0
        });

        return new AuthService(
            new UnitOfWork(DbContext),
            passwordHasher ?? new PasswordHasher(),
            new JwtTokenGenerator(jwtOptions, clock),
            new RegisterRequestValidator(),
            new LoginRequestValidator(),
            clock);
    }

    [Fact]
    public async Task RegisterAsync_NormalizesEmailHashesPasswordAssignsStudentAndIssuesToken()
    {
        var service = CreateService();

        var result = await service.RegisterAsync(new RegisterRequestDTO(
            "  Ada Lovelace  ",
            "  ADA@Example.COM ",
            "SecurePass123"));

        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.Equal(FixedUtc.AddMinutes(60), result.ExpiresAt);
        Assert.Equal("Ada Lovelace", result.User.Name);
        Assert.Equal("ada@example.com", result.User.Email);

        await using var verifyContext = CreateContext();
        var stored = await verifyContext.Users.SingleAsync(u => u.Id == result.User.Id);
        Assert.Equal("ada@example.com", stored.Email);
        Assert.Equal(UserRole.Student, stored.Role);
        Assert.Equal(FixedUtc.UtcDateTime, stored.JoinedAt);
        Assert.NotEqual("SecurePass123", stored.PasswordHash);
        Assert.True(new PasswordHasher().VerifyHashedPassword(stored.PasswordHash, "SecurePass123"));
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmailDifferentCase_ThrowsConflictException()
    {
        var service = CreateService();

        await service.RegisterAsync(new RegisterRequestDTO("User One", "duplicate@example.com", "Password123"));
        ClearTracker();

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.RegisterAsync(new RegisterRequestDTO("User Two", "DUPLICATE@example.com", "Password456")));
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ReturnsTokenAndUser()
    {
        var service = CreateService();
        var registered = await service.RegisterAsync(
            new RegisterRequestDTO("Grace Hopper", "grace@example.com", "Compiler99"));
        ClearTracker();

        var login = await service.LoginAsync(new LoginRequestDTO("  GRACE@EXAMPLE.COM  ", "Compiler99"));

        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        Assert.Equal(registered.User.Id, login.User.Id);
        Assert.Equal("grace@example.com", login.User.Email);
    }

    [Fact]
    public async Task LoginAsync_MissingEmailAndWrongPassword_ThrowIdenticalUnauthorizedMessage()
    {
        var service = CreateService();
        await service.RegisterAsync(new RegisterRequestDTO("Alan Turing", "alan@example.com", "Enigma1940"));
        ClearTracker();

        var missingEmailEx = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequestDTO("nobody@example.com", "Enigma1940")));

        var wrongPasswordEx = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequestDTO("alan@example.com", "WrongPass999")));

        Assert.Equal(missingEmailEx.Message, wrongPasswordEx.Message);
    }

    [Fact]
    public async Task LoginAsync_UnknownEmail_StillVerifiesOnePasswordHash()
    {
        var hasher = new CountingPasswordHasher();
        var service = CreateService(hasher);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => service.LoginAsync(new LoginRequestDTO("nobody@example.com", "SecurePass123")));

        Assert.Equal(1, hasher.VerifyCount);
    }

    [Fact]
    public async Task RegisterAndLogin_WithInvalidInput_ThrowValidationException()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.RegisterAsync(new RegisterRequestDTO("", "bad-email", "short")));

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.LoginAsync(new LoginRequestDTO("not-an-email", "")));
    }

    private sealed class CountingPasswordHasher : IPasswordHasher
    {
        private readonly PasswordHasher _inner = new();

        public int VerifyCount { get; private set; }

        public string HashPassword(string password) => _inner.HashPassword(password);

        public bool VerifyHashedPassword(string hashedPassword, string providedPassword)
        {
            VerifyCount++;
            return _inner.VerifyHashedPassword(hashedPassword, providedPassword);
        }
    }
}
