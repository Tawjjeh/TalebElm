using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class AuthEndpointsTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AuthEndpointsTests(TalebElmApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RegisterAndLogin_IssueWorkingStudentJwtAndNeverExposePasswordOrHash()
    {
        using var client = _factory.CreateClient();
        var email = $"learner-{Guid.NewGuid():N}@example.test";
        const string password = "StrongPassword123";

        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("New Learner", email.ToUpperInvariant(), password));

        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var registerRaw = await registerResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(password, registerRaw, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", registerRaw, StringComparison.OrdinalIgnoreCase);

        var registered = JsonSerializer.Deserialize<AuthTokenResponse>(
            registerRaw,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(registered);
        Assert.False(string.IsNullOrWhiteSpace(registered.Token));
        Assert.Equal(email, registered.User.Email);

        // Issued JWT must pass real JWT bearer validation on StudentOnly routes.
        using (var studentTrackReq = new HttpRequestMessage(HttpMethod.Get, $"/api/tracks/{_factory.PublishedTrackId}"))
        {
            studentTrackReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registered.Token);
            using var trackResp = await client.SendAsync(studentTrackReq);
            Assert.Equal(HttpStatusCode.OK, trackResp.StatusCode);
        }

        // Issued Student JWT must be rejected with 403 on AdminOnly routes.
        using (var adminReq = new HttpRequestMessage(HttpMethod.Patch, $"/api/tracks/{_factory.DraftTrackId}/publish"))
        {
            adminReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registered.Token);
            using var adminResp = await client.SendAsync(adminReq);
            Assert.Equal(HttpStatusCode.Forbidden, adminResp.StatusCode);
        }

        // Duplicate email registration must return 409 Conflict.
        var duplicateResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("Duplicate Learner", email, "AnotherPass123"));
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        // Login with valid credentials returns 200 OK and a working JWT.
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequestDTO(email, password));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginRaw = await loginResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(password, loginRaw, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", loginRaw, StringComparison.OrdinalIgnoreCase);

        var loggedIn = JsonSerializer.Deserialize<AuthTokenResponse>(
            loginRaw,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(loggedIn);
        Assert.Equal(registered.User.Id, loggedIn.User.Id);
    }

    [Fact]
    public async Task Login_AsSeededAdmin_IssuesTokenAcceptedByAdminOnlyPolicy()
    {
        var adminEmail = $"admin-{Guid.NewGuid():N}@example.test";
        const string adminPassword = "AdminPassword42";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            db.Users.Add(new User
            {
                Name = "Platform Admin",
                Email = adminEmail,
                PasswordHash = hasher.HashPassword(adminPassword),
                Role = UserRole.Admin
            });
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequestDTO(adminEmail, adminPassword));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);

        // Admin token succeeds on AdminOnly route (unlocking a module for seeded student).
        using var unlockReq = new HttpRequestMessage(HttpMethod.Post, "/api/progress/unlock")
        {
            Content = JsonContent.Create(new AdminUnlockModuleRequest(_factory.StudentId, _factory.UnlockedModuleId))
        };
        unlockReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        using var unlockResp = await client.SendAsync(unlockReq);
        Assert.Equal(HttpStatusCode.OK, unlockResp.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailAndWrongPassword_ReturnIdentical401Detail()
    {
        using var client = _factory.CreateClient();
        var email = $"badcreds-{Guid.NewGuid():N}@example.test";

        var register = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("Test User", email, "ValidPass123"));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var unknownEmailResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequestDTO($"missing-{Guid.NewGuid():N}@example.test", "ValidPass123"));
        var wrongPasswordResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequestDTO(email, "WrongPass999"));

        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmailResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPasswordResponse.StatusCode);

        using var doc1 = JsonDocument.Parse(await unknownEmailResponse.Content.ReadAsStringAsync());
        using var doc2 = JsonDocument.Parse(await wrongPasswordResponse.Content.ReadAsStringAsync());

        Assert.Equal(
            doc1.RootElement.GetProperty("detail").GetString(),
            doc2.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task RegisterAndLogin_InvalidPayload_Return400WithValidationErrors()
    {
        using var client = _factory.CreateClient();

        var badRegister = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequestDTO("", "not-email", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, badRegister.StatusCode);

        var badLogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequestDTO("not-email", ""));
        Assert.Equal(HttpStatusCode.BadRequest, badLogin.StatusCode);
    }
}
