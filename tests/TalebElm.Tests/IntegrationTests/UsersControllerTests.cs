using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Full HTTP integration tests for <c>/api/users/*</c> covering self access,
/// <c>AdminOnly</c> management, password hashing, email uniqueness, and
/// dependent delete conflicts.
/// </summary>
public class UsersControllerTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public UsersControllerTests(TalebElmApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GetMe_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/users/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMe_WithStudentToken_ReturnsOwnProfileWithoutPasswordHash()
    {
        using var client = CreateClient(_factory.StudentId, UserRole.Student);

        using var response = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("password", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hash", rawJson, StringComparison.OrdinalIgnoreCase);

        var profile = await response.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(profile);
        Assert.Equal(_factory.StudentId, profile!.Id);
        Assert.Equal("student@example.test", profile.Email);
        Assert.Equal((int)UserRole.Student, profile.Role);
    }

    [Fact]
    public async Task GetById_StudentReadsSelf_Returns200_AndOtherUser_Returns403()
    {
        using var client = CreateClient(_factory.StudentId, UserRole.Student);

        using var ownResponse = await client.GetAsync($"/api/users/{_factory.StudentId}");
        using var otherResponse = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.OK, ownResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherResponse.StatusCode);
    }

    [Fact]
    public async Task GetById_AdminReadsAnyUser_Returns200_AndMissing_Returns404()
    {
        using var client = CreateClient(Guid.NewGuid(), UserRole.Admin);

        using var existingResponse = await client.GetAsync($"/api/users/{_factory.StudentId}");
        using var missingResponse = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.OK, existingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task AdminRoutes_WithStudentToken_Return403_AndAnonymous_Return401()
    {
        using var anon = _factory.CreateClient();
        using var student = CreateClient(_factory.StudentId, UserRole.Student);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/users")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await student.PostAsJsonAsync(
                "/api/users",
                new AdminCreateUserRequest("Blocked", "blocked@example.test", "Password1", (int)UserRole.Student))).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await student.PutAsJsonAsync(
                $"/api/users/{_factory.StudentId}",
                new UpdateUserRequest("Blocked", "blocked@example.test", (int)UserRole.Admin))).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await student.DeleteAsync($"/api/users/{_factory.StudentId}")).StatusCode);
    }

    [Fact]
    public async Task GetPaged_WithAdminToken_ReturnsPagedUsers()
    {
        using var admin = CreateClient(Guid.NewGuid(), UserRole.Admin);

        using var response = await admin.GetAsync("/api/users?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = await response.Content.ReadFromJsonAsync<PagedResult<UserProfileResponse>>();
        Assert.NotNull(page);
        Assert.True(page!.TotalCount >= 1);
        Assert.Contains(page.Items, u => u.Id == _factory.StudentId);
    }

    [Fact]
    public async Task AdminCreateUpdateDelete_FullLifecycle_SucceedsAndHashesPassword()
    {
        using var admin = CreateClient(Guid.NewGuid(), UserRole.Admin);
        var email = $"user-{Guid.NewGuid():N}@Example.Test";

        using var createResp = await admin.PostAsJsonAsync(
            "/api/users",
            new AdminCreateUserRequest("  Grace Hopper  ", email, "Password123", (int)UserRole.Student));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        var rawCreate = await createResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Password123", rawCreate, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", rawCreate, StringComparison.OrdinalIgnoreCase);

        var created = await createResp.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(created);
        Assert.Equal("Grace Hopper", created!.Name);
        Assert.Equal(email.ToLowerInvariant(), created.Email);

        // Verify password was stored hashed, never raw.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.Users.FindAsync(created.Id);
            Assert.NotNull(entity);
            Assert.False(string.IsNullOrWhiteSpace(entity!.PasswordHash));
            Assert.NotEqual("Password123", entity.PasswordHash);
        }

        // Duplicate email (case-insensitive) -> 409 Conflict.
        using var dupResp = await admin.PostAsJsonAsync(
            "/api/users",
            new AdminCreateUserRequest("Clone", email.ToUpperInvariant(), "Password123", (int)UserRole.Student));
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Update name, email, and role -> 200 OK.
        var updatedEmail = $"updated-{Guid.NewGuid():N}@Example.Test";
        using var updateResp = await admin.PutAsJsonAsync(
            $"/api/users/{created.Id}",
            new UpdateUserRequest("Grace M. Hopper", updatedEmail, (int)UserRole.Admin));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.Equal("Grace M. Hopper", updated!.Name);
        Assert.Equal(updatedEmail.ToLowerInvariant(), updated.Email);
        Assert.Equal((int)UserRole.Admin, updated.Role);

        // Delete clean user with no enrollments/progress -> 204 No Content.
        using var deleteResp = await admin.DeleteAsync($"/api/users/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        // Deleting again -> 404 Not Found.
        using var deleteAgain = await admin.DeleteAsync($"/api/users/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, deleteAgain.StatusCode);
    }

    [Fact]
    public async Task AdminCreateAndUpdate_InvalidPayload_Returns400()
    {
        using var admin = CreateClient(Guid.NewGuid(), UserRole.Admin);

        using var weakPwd = await admin.PostAsJsonAsync(
            "/api/users",
            new AdminCreateUserRequest("User", "valid@example.test", "abcdefg", (int)UserRole.Student));
        using var badEmail = await admin.PutAsJsonAsync(
            $"/api/users/{_factory.StudentId}",
            new UpdateUserRequest("User", "not-an-email", (int)UserRole.Student));
        using var badRole = await admin.PostAsJsonAsync(
            "/api/users",
            new AdminCreateUserRequest("User", "role@example.test", "Password123", 99));

        Assert.Equal(HttpStatusCode.BadRequest, weakPwd.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_WithExistingEnrollmentsOrProgress_Returns409()
    {
        using var admin = CreateClient(Guid.NewGuid(), UserRole.Admin);

        // _factory.StudentId is seeded with a TrackEnrollment and UserProgress rows.
        using var response = await admin.DeleteAsync($"/api/users/{_factory.StudentId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private HttpClient CreateClient(Guid userId, UserRole role)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.Create(userId: userId, role: role));
        return client;
    }
}
