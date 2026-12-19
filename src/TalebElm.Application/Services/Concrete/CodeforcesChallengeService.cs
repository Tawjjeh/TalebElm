using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class CodeforcesChallengeService(
    IUnitOfWork unitOfWork,
    ICodeforcesClient codeforcesClient,
    TimeProvider? timeProvider = null) : ICodeforcesChallengeService
{
    private const string TokenPrefix = "taleb-elm-verify-";
    private const int HandleMinLength = 3;
    private const int HandleMaxLength = 24;
    private const int TokenByteCount = 16;
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(15);
    private static readonly Regex HandlePattern = new("^[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant);

    public async Task<ExternalAccountResponse> GenerateChallengeAsync(Guid userId, string handle, CancellationToken ct = default)
    {
        var trimmedHandle = ValidateHandle(handle);

        var user = await unitOfWork.Users.GetByIdAsync(userId, ct);
        if (user is null)
            throw new NotFoundException($"User with id '{userId}' was not found.");

        var verifiedHandleOwner = await unitOfWork.UserExternalAccounts
            .GetVerifiedByPlatformAndHandleAsync(ExternalPlatform.Codeforces, trimmedHandle, ct);
        if (verifiedHandleOwner is not null)
            throw new ConflictException("This Codeforces handle is already verified.");

        var account = await unitOfWork.UserExternalAccounts
            .GetByUserAndPlatformAsync(userId, ExternalPlatform.Codeforces, ct);
        if (account is { Status: AccountVerificationStatus.Verified })
            throw new ConflictException("The user already has a verified Codeforces account.");

        var token = CreateToken();
        var expiresAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime.Add(ChallengeLifetime);

        if (account is null)
        {
            account = new UserExternalAccount
            {
                UserId = userId,
                Platform = ExternalPlatform.Codeforces
            };
            await unitOfWork.UserExternalAccounts.AddAsync(account, ct);
        }

        account.Handle = trimmedHandle;
        account.Status = AccountVerificationStatus.Pending;
        account.VerificationToken = token;
        account.TokenExpiresAtUtc = expiresAtUtc;

        await unitOfWork.SaveChangesAsync(ct);

        return new ExternalAccountResponse(
            account.Id,
            (int)account.Platform,
            account.Handle,
            (int)account.Status,
            token,
            ToDateTimeOffset(account.TokenExpiresAtUtc),
            ToDateTimeOffset(account.VerifiedAtUtc));
    }

    public async Task<ExternalAccountResponse> VerifyHandleOwnershipAsync(Guid userId, CancellationToken ct = default)
    {
        var account = await unitOfWork.UserExternalAccounts
            .GetByUserAndPlatformAsync(userId, ExternalPlatform.Codeforces, ct);
        if (account is null)
            throw new NotFoundException("No Codeforces account was found for this user.");

        if (account.Status != AccountVerificationStatus.Pending)
            throw new ConflictException("The Codeforces account is not awaiting verification.");

        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var token = account.VerificationToken;

        // An empty token would match any profile ("abc".Contains("") is true), so it must be rejected here.
        if (string.IsNullOrEmpty(token) || account.TokenExpiresAtUtc is not { } expiresAtUtc || expiresAtUtc <= now)
            throw new ValidationException("The verification token has expired. Generate a new one.");

        // Decision 31: call the external service before any write. An
        // ExternalServiceUnavailableException propagates (503) with nothing changed.
        var profile = await codeforcesClient.GetUserProfileAsync(account.Handle, ct);

        var tokenFound = profile is not null
            && (ContainsToken(profile.FirstName, token) || ContainsToken(profile.Organization, token));
        if (!tokenFound)
            throw new ValidationException("The verification token was not found in the Codeforces profile.");

        account.Status = AccountVerificationStatus.Verified;
        account.VerifiedAtUtc = now;
        account.VerificationToken = null;
        account.TokenExpiresAtUtc = null;

        await unitOfWork.SaveChangesAsync(ct);

        return new ExternalAccountResponse(
            account.Id,
            (int)account.Platform,
            account.Handle,
            (int)account.Status,
            account.VerificationToken,
            ToDateTimeOffset(account.TokenExpiresAtUtc),
            ToDateTimeOffset(account.VerifiedAtUtc));
    }

    private static bool ContainsToken(string? field, string token)
        => field is not null && field.Contains(token, StringComparison.Ordinal);


    private static string ValidateHandle(string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
            throw new ValidationException("A Codeforces handle is required.");

        var trimmed = handle.Trim();
        if (trimmed.Length < HandleMinLength || trimmed.Length > HandleMaxLength)
            throw new ValidationException(
                $"A Codeforces handle must be between {HandleMinLength} and {HandleMaxLength} characters.");

        if (!HandlePattern.IsMatch(trimmed))
            throw new ValidationException(
                "A Codeforces handle may only contain letters, digits, underscores, dots, and hyphens.");

        return trimmed;
    }

    private static string CreateToken()
    {
        Span<byte> randomBytes = stackalloc byte[TokenByteCount];
        RandomNumberGenerator.Fill(randomBytes);
        var token = TokenPrefix + Convert.ToHexString(randomBytes).ToLowerInvariant();
        randomBytes.Clear();
        return token;
    }

    private static DateTimeOffset? ToDateTimeOffset(DateTime? value)
        => value is { } utc ? new DateTimeOffset(utc, TimeSpan.Zero) : null;
}
