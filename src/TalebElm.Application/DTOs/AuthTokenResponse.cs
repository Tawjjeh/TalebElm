namespace TalebElm.Application.DTOs;

/// <summary>
/// Returned on successful registration or login with a signed JWT access token.
/// No refresh token is issued in the MVP (Decision 1).
/// </summary>
/// <param name="Token">The signed JWT bearer access token.</param>
/// <param name="ExpiresAt">UTC timestamp when the access token expires.</param>
/// <param name="User">The authenticated user's safe profile summary.</param>
public record AuthTokenResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    UserResponse User);
