using System.Globalization;
using Microsoft.Extensions.Options;
using TalebElm.Application.DTOs;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public sealed class GitHubOAuthService(
    IUnitOfWork unitOfWork,
    IGitHubOAuthStateStore stateStore,
    IGitHubOAuthClient gitHubOAuthClient,
    IOptions<GitHubOAuthOptions> options,
    TimeProvider? timeProvider = null) : IGitHubOAuthService
{
    private const int HandleMaxLength = 64;

    public async Task<GitHubOAuthStartResponse> StartAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await unitOfWork.Users.GetByIdAsync(userId, ct);
        if (user is null)
            throw new NotFoundException($"User with id '{userId}' was not found.");

        var existing = await unitOfWork.UserExternalAccounts
            .GetByUserAndPlatformAsync(userId, ExternalPlatform.GitHub, ct);
        if (existing is { Status: AccountVerificationStatus.Verified })
            throw new ConflictException("The user already has a verified GitHub account.");

        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.ClientId))
            throw new ExternalServiceUnavailableException("GitHub OAuth is not configured.");

        var state = stateStore.CreateState(userId);
        var authorizeEndpoint = string.IsNullOrWhiteSpace(config.AuthorizeEndpoint)
            ? "https://github.com/login/oauth/authorize"
            : config.AuthorizeEndpoint.TrimEnd('?', '&');

        var queryParts = new List<string>
        {
            $"client_id={Uri.EscapeDataString(config.ClientId.Trim())}",
            "scope=read%3Auser",
            $"state={Uri.EscapeDataString(state)}"
        };

        if (!string.IsNullOrWhiteSpace(config.CallbackUri))
            queryParts.Add($"redirect_uri={Uri.EscapeDataString(config.CallbackUri.Trim())}");

        var separator = authorizeEndpoint.Contains('?') ? '&' : '?';
        var authorizeUrl = $"{authorizeEndpoint}{separator}{string.Join('&', queryParts)}";

        return new GitHubOAuthStartResponse(authorizeUrl);
    }

    public async Task<string> CompleteCallbackAsync(string? code, string? state, CancellationToken ct = default)
    {
        if (!stateStore.TryConsumeState(state, out var userId))
            throw new ValidationException("Invalid, expired, or already used GitHub OAuth state.");

        if (string.IsNullOrWhiteSpace(code))
            throw new ValidationException("Authorization code is required.");

        // External call happens before any database mutation so outages return 503 with zero DB changes.
        var gitHubUser = await gitHubOAuthClient.ExchangeCodeForUserAsync(code.Trim(), ct);

        if (gitHubUser.Id <= 0 || string.IsNullOrWhiteSpace(gitHubUser.Login))
            throw new ExternalServiceUnavailableException("GitHub returned an invalid user identity.");

        var numericId = gitHubUser.Id.ToString(CultureInfo.InvariantCulture);
        var handle = gitHubUser.Login.Trim();
        if (handle.Length > HandleMaxLength)
            throw new ExternalServiceUnavailableException("GitHub returned an unsupported login length.");

        var user = await unitOfWork.Users.GetByIdAsync(userId, ct);
        if (user is null)
            throw new NotFoundException($"User with id '{userId}' was not found.");

        var numericOwner = await unitOfWork.UserExternalAccounts
            .GetByPlatformAndExternalNumericIdAsync(ExternalPlatform.GitHub, numericId, ct);
        if (numericOwner is not null)
            throw new ConflictException("This GitHub account is already linked.");

        var verifiedHandleOwner = await unitOfWork.UserExternalAccounts
            .GetVerifiedByPlatformAndHandleAsync(ExternalPlatform.GitHub, handle, ct);
        if (verifiedHandleOwner is not null)
            throw new ConflictException("This GitHub handle is already verified.");

        var account = await unitOfWork.UserExternalAccounts
            .GetByUserAndPlatformAsync(userId, ExternalPlatform.GitHub, ct);
        if (account is { Status: AccountVerificationStatus.Verified })
            throw new ConflictException("The user already has a verified GitHub account.");

        if (account is null)
        {
            account = new UserExternalAccount
            {
                UserId = userId,
                Platform = ExternalPlatform.GitHub
            };
            await unitOfWork.UserExternalAccounts.AddAsync(account, ct);
        }

        account.ExternalNumericId = numericId;
        account.Handle = handle;
        account.Status = AccountVerificationStatus.Verified;
        account.VerifiedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        account.VerificationToken = null;
        account.TokenExpiresAtUtc = null;

        await unitOfWork.SaveChangesAsync(ct);

        var redirectUri = options.Value.FrontendRedirectUri;
        return string.IsNullOrWhiteSpace(redirectUri)
            ? "/settings/external-accounts?github=linked"
            : redirectUri;
    }
}
