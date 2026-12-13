using TalebElm.Domain.Entities;

namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Generates signed JWT bearer access tokens for authenticated users (Decision 1).
/// </summary>
public interface IJwtTokenGenerator
{
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user);
}
