using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Handles GitHub OAuth account-linking initiation and callback verification (Decision 33).
/// </summary>
public interface IGitHubOAuthService
{
    Task<GitHubOAuthStartResponse> StartAsync(Guid userId, CancellationToken ct = default);
    Task<string> CompleteCallbackAsync(string? code, string? state, CancellationToken ct = default);
}
