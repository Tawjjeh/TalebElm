using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Mints JWTs signed with the test factory's key so the real bearer handler can
/// validate them. Only tests use this; the API never issues tokens yet.
/// </summary>
internal static class TestJwtTokenFactory
{
    public static string Create(
        Guid? userId = null,
        UserRole role = UserRole.Student,
        string issuer = TalebElmApiFactory.JwtIssuer,
        string audience = TalebElmApiFactory.JwtAudience,
        DateTime? expires = null)
    {
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(TalebElmApiFactory.JwtKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString()),
                new Claim(ClaimTypes.Role, role.ToString())
            ],
            expires: expires ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
