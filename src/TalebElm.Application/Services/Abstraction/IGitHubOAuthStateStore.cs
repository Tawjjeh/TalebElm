namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Issues and validates HMAC-signed, single-use OAuth state tokens bound to a user id.
/// </summary>
public interface IGitHubOAuthStateStore
{
    string CreateState(Guid userId);
    bool TryConsumeState(string? state, out Guid userId);
}
