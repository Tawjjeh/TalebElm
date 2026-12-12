namespace TalebElm.Application.Options;

/// <summary>
/// Configuration settings for GitHub OAuth account linking (Decision 33),
/// bound to the <c>GitHubOAuth</c> configuration section.
/// Secrets must be supplied via environment variables or user secrets, never committed.
/// </summary>
public sealed class GitHubOAuthOptions
{
    public const string SectionName = "GitHubOAuth";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string CallbackUri { get; set; } = string.Empty;
    public string FrontendRedirectUri { get; set; } = "/settings/external-accounts?github=linked";
    public string AuthorizeEndpoint { get; set; } = "https://github.com/login/oauth/authorize";
    public string TokenEndpoint { get; set; } = "https://github.com/login/oauth/access_token";
    public string UserEndpoint { get; set; } = "https://api.github.com/user";
    public string StateSigningKey { get; set; } = string.Empty;
    public int StateLifetimeMinutes { get; set; } = 10;
    public int TimeoutSeconds { get; set; } = 10;
}
