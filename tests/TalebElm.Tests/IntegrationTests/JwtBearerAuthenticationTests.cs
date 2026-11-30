using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Exercises the JWT bearer scheme through the real HTTP pipeline, not by
/// setting <c>HttpContext.User</c> directly. A protected endpoint must answer
/// 401 for anonymous, expired, or wrongly-issued tokens and 200 for a valid
/// Student token.
/// </summary>
public class JwtBearerAuthenticationTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public JwtBearerAuthenticationTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetTrack_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/tracks/{_factory.PublishedTrackId}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetTrack_WithValidStudentToken_Returns200()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/tracks/{_factory.PublishedTrackId}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, UserRole.Student.ToString())
                ]));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetTrack_WithExpiredToken_Returns401()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/tracks/{_factory.PublishedTrackId}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                expires: DateTime.UtcNow.AddMinutes(-5),
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, UserRole.Student.ToString())
                ]));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetTrack_WithWrongIssuerToken_Returns401()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/tracks/{_factory.PublishedTrackId}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                issuer: "AnotherIssuer",
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, UserRole.Student.ToString())
                ]));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string CreateToken(
        string issuer = TalebElmApiFactory.JwtIssuer,
        string audience = TalebElmApiFactory.JwtAudience,
        DateTime? expires = null,
        params Claim[] claims)
    {
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(TalebElmApiFactory.JwtKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
