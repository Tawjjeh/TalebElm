using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.IntegrationTests;

/// <summary>
/// Boots the real API pipeline for authentication tests: the JWT bearer scheme,
/// authorization policies, controllers, Application services, and a shared
/// in-memory SQLite database. No external identity provider or database file is
/// used.
/// </summary>
public sealed class TalebElmApiFactory : WebApplicationFactory<Program>
{
    public const string JwtKey = "IntegrationTestsOnlySecretKey1234567890";
    public const string JwtIssuer = "TalebElm.Tests";
    public const string JwtAudience = "TalebElm.Tests.Api";

    private readonly string _connectionString;
    private readonly SqliteConnection _keepAlive;
    private Guid _publishedTrackId;
    private Guid _draftTrackId;

    public TalebElmApiFactory()
    {
        _connectionString =
            $"Data Source=file:talebelm-tests-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    /// <summary>
    /// A published Track with one Module, seeded when the host is created.
    /// </summary>
    public Guid PublishedTrackId => _publishedTrackId;

    /// <summary>
    /// A draft Track with one Module, seeded when the host is created.
    /// </summary>
    public Guid DraftTrackId => _draftTrackId;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TalebElm", _connectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Jwt:Issuer", JwtIssuer);
        builder.UseSetting("Jwt:Audience", JwtAudience);
        builder.UseSetting("Jwt:AccessTokenMinutes", "60");
        builder.UseSetting("Jwt:ClockSkewSeconds", "0");
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        SeedDatabase(host.Services);
        return host;
    }

    private void SeedDatabase(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();

        var track = new Track
        {
            Name = "Backend",
            Description = "Backend track",
            Status = TrackStatus.Published
        };
        db.Tracks.Add(track);
        db.Modules.Add(new Module
        {
            Track = track,
            Title = "Module 1",
            Summary = "First module",
            Order = 1
        });
        var draftTrack = new Track
        {
            Name = "Draft track",
            Description = "Draft track",
            Status = TrackStatus.Draft
        };
        db.Tracks.Add(draftTrack);
        db.Modules.Add(new Module
        {
            Track = draftTrack,
            Title = "Draft module",
            Summary = "First module",
            Order = 1
        });
        db.SaveChanges();

        _publishedTrackId = track.Id;
        _draftTrackId = draftTrack.Id;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _keepAlive.Dispose();
    }
}
