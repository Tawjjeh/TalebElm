using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Infrastructure.Authentication;

namespace TalebElm.Api.Authentication;

/// <summary>
/// Signs HS256 JWT bearer access tokens using the validated <see cref="JwtOptions"/> configuration.
/// </summary>
public sealed class JwtTokenGenerator(
    IOptions<JwtOptions> jwtOptions,
    TimeProvider? timeProvider = null) : IJwtTokenGenerator
{
    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var options = jwtOptions.Value;
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var expiresAt = now.AddMinutes(options.AccessTokenMinutes);

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var securityToken = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler().WriteToken(securityToken);
        return (token, expiresAt);
    }
}
