using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

public class AdminTrackCrudTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AdminTrackCrudTests(TalebElmApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClientAs(UserRole? role)
    {
        var client = _factory.CreateClient();
        if (role.HasValue)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.Create(role: role.Value));
        }

        return client;
    }

    private async Task<Guid> CreateIsolatedTrackAsync(bool withEnrollment = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = new Track
        {
            Name = $"Crud Track {Guid.NewGuid():N}",
            Description = "Track for CRUD tests",
            Status = TrackStatus.Draft
        };
        db.Tracks.Add(track);

        if (withEnrollment)
        {
            db.TrackEnrollments.Add(new TrackEnrollment
            {
                UserId = _factory.StudentId,
                TrackId = track.Id,
                EnrolledAt = DateTimeOffset.UtcNow
            });
        }

        await db.SaveChangesAsync();
        return track.Id;
    }

    [Fact]
    public async Task WriteRoutes_WithoutToken_Return401()
    {
        using var client = CreateClientAs(null);
        var trackId = _factory.DraftTrackId;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(
            "/api/tracks",
            new CreateTrackRequest("Track", "Description"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(
            $"/api/tracks/{trackId}",
            new UpdateTrackRequest("Track", "Description"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(
            $"/api/tracks/{trackId}")).StatusCode);
    }

    [Fact]
    public async Task WriteRoutes_AsStudent_Return403()
    {
        using var client = CreateClientAs(UserRole.Student);
        var trackId = _factory.DraftTrackId;

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            "/api/tracks",
            new CreateTrackRequest("Track", "Description"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(
            $"/api/tracks/{trackId}",
            new UpdateTrackRequest("Track", "Description"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(
            $"/api/tracks/{trackId}")).StatusCode);
    }

    [Fact]
    public async Task CreateUpdateDeleteDraftTrack_ViaHttp_ReturnsExpectedStatusCodes()
    {
        using var admin = CreateClientAs(UserRole.Admin);

        var create = await admin.PostAsJsonAsync(
            "/api/tracks",
            new CreateTrackRequest("New Track", "New description"));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<TrackResponse>();
        Assert.NotNull(created);
        Assert.Equal("New Track", created.Name);
        Assert.Equal((int)TrackStatus.Draft, created.Status);
        Assert.Equal($"/api/tracks/{created.Id}", create.Headers.Location?.OriginalString);

        var update = await admin.PutAsJsonAsync(
            $"/api/tracks/{created.Id}",
            new UpdateTrackRequest("Renamed Track", "Renamed description"));

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<TrackResponse>();
        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Renamed Track", updated.Name);
        Assert.Equal("Renamed description", updated.Description);

        var delete = await admin.DeleteAsync($"/api/tracks/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Null(await db.Tracks.FindAsync(created.Id));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(
            $"/api/tracks/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task UpdatePublishedTrack_Returns400AndLeavesRowUnchanged()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var trackId = _factory.PublishedTrackId;

        var update = await admin.PutAsJsonAsync(
            $"/api/tracks/{trackId}",
            new UpdateTrackRequest("Renamed", "Renamed description"));

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = await db.Tracks.FindAsync(trackId);
        Assert.NotNull(track);
        Assert.Equal(TrackStatus.Published, track.Status);
        Assert.Equal("Backend", track.Name);
    }

    [Fact]
    public async Task CreateTrack_WithInvalidPayload_Returns400()
    {
        using var admin = CreateClientAs(UserRole.Admin);

        var response = await admin.PostAsJsonAsync(
            "/api/tracks",
            new CreateTrackRequest(string.Empty, string.Empty));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteTrack_WhenItHasModules_Returns409()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var trackId = _factory.DraftTrackId;

        var delete = await admin.DeleteAsync($"/api/tracks/{trackId}");

        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull(await db.Tracks.FindAsync(trackId));
    }

    [Fact]
    public async Task DeleteTrack_WhenItHasEnrollments_Returns409()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var trackId = await CreateIsolatedTrackAsync(withEnrollment: true);

        var delete = await admin.DeleteAsync($"/api/tracks/{trackId}");

        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull(await db.Tracks.FindAsync(trackId));
    }

    [Fact]
    public async Task UpdateMissingTrack_Returns404()
    {
        using var admin = CreateClientAs(UserRole.Admin);

        var update = await admin.PutAsJsonAsync(
            $"/api/tracks/{Guid.NewGuid()}",
            new UpdateTrackRequest("Renamed", "Renamed description"));

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
    }
}
