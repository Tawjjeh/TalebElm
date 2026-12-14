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

public class AdminModuleCrudTests : IClassFixture<TalebElmApiFactory>
{
    private readonly TalebElmApiFactory _factory;

    public AdminModuleCrudTests(TalebElmApiFactory factory)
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

    private async Task<Guid> CreateIsolatedTrackAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = new Track
        {
            Name = $"Module Crud Track {Guid.NewGuid():N}",
            Description = "Track for module CRUD tests",
            Status = TrackStatus.Draft
        };
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track.Id;
    }

    private async Task<Guid> CreateIsolatedModuleWithProgressAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var track = new Track
        {
            Name = $"Progress Track {Guid.NewGuid():N}",
            Description = "Track for progress guard test",
            Status = TrackStatus.Draft
        };
        var module = new Module
        {
            Track = track,
            Title = "Progress module",
            Summary = "Summary",
            Order = 1
        };
        db.Tracks.Add(track);
        db.Modules.Add(module);
        db.TrackEnrollments.Add(new TrackEnrollment
        {
            UserId = _factory.StudentId,
            TrackId = track.Id,
            EnrolledAt = DateTimeOffset.UtcNow
        });
        db.UserProgresses.Add(new UserProgress
        {
            UserId = _factory.StudentId,
            ModuleId = module.Id,
            TrackId = track.Id,
            IsUnlocked = true
        });
        await db.SaveChangesAsync();
        return module.Id;
    }

    [Fact]
    public async Task WriteRoutes_WithoutToken_Return401()
    {
        using var client = CreateClientAs(null);
        var trackId = _factory.DraftTrackId;
        var moduleId = _factory.UnlockedModuleId;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 1, trackId))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(
            $"/api/modules/{moduleId}",
            new UpdateModuleRequest("Module", "Summary", 1, trackId))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(
            $"/api/modules/{moduleId}")).StatusCode);
    }

    [Fact]
    public async Task WriteRoutes_AsStudent_Return403()
    {
        using var client = CreateClientAs(UserRole.Student);
        var trackId = _factory.DraftTrackId;
        var moduleId = _factory.UnlockedModuleId;

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 1, trackId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(
            $"/api/modules/{moduleId}",
            new UpdateModuleRequest("Module", "Summary", 1, trackId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(
            $"/api/modules/{moduleId}")).StatusCode);
    }

    [Fact]
    public async Task CreateMoveAndDeleteModules_ViaHttp_MaintainsContiguousOrder()
    {
        var trackId = await CreateIsolatedTrackAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var create1 = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module 1", "Summary 1", 1, trackId));
        Assert.Equal(HttpStatusCode.Created, create1.StatusCode);
        var m1 = await create1.Content.ReadFromJsonAsync<ModuleResponse>();
        Assert.NotNull(m1);

        var create2 = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module 2", "Summary 2", 2, trackId));
        Assert.Equal(HttpStatusCode.Created, create2.StatusCode);
        var m2 = await create2.Content.ReadFromJsonAsync<ModuleResponse>();
        Assert.NotNull(m2);

        var create3 = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module 3", "Summary 3", 3, trackId));
        Assert.Equal(HttpStatusCode.Created, create3.StatusCode);
        var m3 = await create3.Content.ReadFromJsonAsync<ModuleResponse>();
        Assert.NotNull(m3);

        var move = await admin.PutAsJsonAsync(
            $"/api/modules/{m3.Id}",
            new UpdateModuleRequest("Module 3 Revised", "Summary 3", 1, trackId));
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        var moved = await move.Content.ReadFromJsonAsync<ModuleResponse>();
        Assert.NotNull(moved);
        Assert.Equal(1, moved.Order);
        Assert.Equal("Module 3 Revised", moved.Title);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var modules = await db.Modules
                .Where(m => m.TrackId == trackId)
                .OrderBy(m => m.Order)
                .ToListAsync();

            Assert.Equal([m3.Id, m1.Id, m2.Id], modules.Select(m => m.Id).ToArray());
            Assert.Equal([1, 2, 3], modules.Select(m => m.Order).ToArray());
        }

        var delete = await admin.DeleteAsync($"/api/modules/{m1.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var modules = await db.Modules
                .Where(m => m.TrackId == trackId)
                .OrderBy(m => m.Order)
                .ToListAsync();

            Assert.Equal([m3.Id, m2.Id], modules.Select(m => m.Id).ToArray());
            Assert.Equal([1, 2], modules.Select(m => m.Order).ToArray());
        }
    }

    [Fact]
    public async Task CreateModule_WithMismatchedTrackId_Returns400()
    {
        var trackId = await CreateIsolatedTrackAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var response = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateModule_WhenTrackIsMissing_Returns404()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var trackId = Guid.NewGuid();

        var response = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 1, trackId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateModule_WithOutOfRangeOrder_Returns400()
    {
        var trackId = await CreateIsolatedTrackAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var response = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 5, trackId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateAndDeleteMissingModule_Return404()
    {
        var trackId = await CreateIsolatedTrackAsync();
        using var admin = CreateClientAs(UserRole.Admin);
        var moduleId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(
            $"/api/modules/{moduleId}",
            new UpdateModuleRequest("Module", "Summary", 1, trackId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(
            $"/api/modules/{moduleId}")).StatusCode);
    }

    [Fact]
    public async Task UpdateModule_WithMismatchedTrackId_Returns400()
    {
        var trackId = await CreateIsolatedTrackAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var create = await admin.PostAsJsonAsync(
            $"/api/tracks/{trackId}/modules",
            new CreateModuleRequest("Module", "Summary", 1, trackId));
        var module = await create.Content.ReadFromJsonAsync<ModuleResponse>();
        Assert.NotNull(module);

        var update = await admin.PutAsJsonAsync(
            $"/api/modules/{module.Id}",
            new UpdateModuleRequest("Module", "Summary", 1, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
    }

    [Fact]
    public async Task DeleteModule_WhenItHasLessonsOrExam_Returns409()
    {
        using var admin = CreateClientAs(UserRole.Admin);
        var moduleId = _factory.UnlockedModuleId;

        var response = await admin.DeleteAsync($"/api/modules/{moduleId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeleteModule_WhenItHasLearnerProgress_Returns409()
    {
        var moduleId = await CreateIsolatedModuleWithProgressAsync();
        using var admin = CreateClientAs(UserRole.Admin);

        var response = await admin.DeleteAsync($"/api/modules/{moduleId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
