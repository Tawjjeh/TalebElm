using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class AuthService(
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator,
    IValidator<RegisterRequestDTO> registerValidator,
    IValidator<LoginRequestDTO> loginValidator,
    TimeProvider? timeProvider = null) : IAuthService
{
    private const string InvalidCredentialsMessage = "Invalid email or password.";

    // Verified against when the email is unknown, so both failures cost one hash check.
    private static string? _unknownUserHash;

    public async Task<AuthTokenResponse> RegisterAsync(RegisterRequestDTO request, CancellationToken ct = default)
    {
        var normalized = new RegisterRequestDTO(
            request.Name?.Trim() ?? string.Empty,
            request.Email?.Trim().ToLowerInvariant() ?? string.Empty,
            request.Password ?? string.Empty);

        await registerValidator.ValidateAndThrowAsync(normalized, ct);

        var existing = await unitOfWork.Users.GetByEmailAsync(normalized.Email, ct);
        if (existing is not null)
            throw new ConflictException("An account with this email already exists.");

        var user = new User
        {
            Name = normalized.Name,
            Email = normalized.Email,
            PasswordHash = passwordHasher.HashPassword(normalized.Password),
            Role = UserRole.Student,
            JoinedAt = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime
        };

        await unitOfWork.Users.AddAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var (token, expiresAt) = jwtTokenGenerator.GenerateAccessToken(user);

        return new AuthTokenResponse(
            token,
            expiresAt,
            new UserResponse(user.Id, user.Name, user.Email));
    }

    public async Task<AuthTokenResponse> LoginAsync(LoginRequestDTO request, CancellationToken ct = default)
    {
        var normalized = new LoginRequestDTO(
            request.Email?.Trim().ToLowerInvariant() ?? string.Empty,
            request.Password ?? string.Empty);

        await loginValidator.ValidateAndThrowAsync(normalized, ct);

        var user = await unitOfWork.Users.GetByEmailAsync(normalized.Email, ct);
        var hash = user?.PasswordHash
            ?? (_unknownUserHash ??= passwordHasher.HashPassword(Guid.NewGuid().ToString()));
        var passwordMatches = passwordHasher.VerifyHashedPassword(hash, normalized.Password);
        if (user is null || !passwordMatches)
            throw new UnauthorizedException(InvalidCredentialsMessage);

        var (token, expiresAt) = jwtTokenGenerator.GenerateAccessToken(user);

        return new AuthTokenResponse(
            token,
            expiresAt,
            new UserResponse(user.Id, user.Name, user.Email));
    }
}
