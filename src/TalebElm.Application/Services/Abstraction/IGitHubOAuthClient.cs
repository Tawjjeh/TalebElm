using TalebElm.Application.DTOs.External;

namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Exchanges a GitHub OAuth authorization code for the authenticated GitHub user's
/// immutable numeric id and login, discarding the access token immediately without
/// persisting or logging it.
/// </summary>
public interface IGitHubOAuthClient
{
    Task<GitHubUser> ExchangeCodeForUserAsync(string code, CancellationToken ct = default);
}
