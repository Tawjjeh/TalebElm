namespace TalebElm.Application.DTOs;

/// <summary>
/// Contains the GitHub OAuth authorization URL with a signed single-use state token.
/// </summary>
/// <param name="AuthorizeUrl">The full GitHub OAuth authorize URL to redirect the learner to.</param>
public record GitHubOAuthStartResponse(string AuthorizeUrl);
