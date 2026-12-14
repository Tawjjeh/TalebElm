using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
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
public class TalebElmApiFactory : WebApplicationFactory<Program>
{
    public const string JwtKey = "IntegrationTestsOnlySecretKey1234567890";
    public const string JwtIssuer = "TalebElm.Tests";
    public const string JwtAudience = "TalebElm.Tests.Api";

    private readonly string _connectionString;
    private readonly SqliteConnection _keepAlive;
    private readonly int _loginRateLimitPermit;
    private Guid _publishedTrackId;
    private Guid _draftTrackId;
    private Guid _unlockedModuleId;
    private Guid _lockedModuleId;
    private Guid _draftModuleId;
    private Guid _firstLessonId;
    private Guid _secondLessonId;
    private Guid _lockedLessonId;
    private Guid _draftLessonId;
    private Guid _studentId;
    private Guid _unlockedExamId;
    private Guid _lockedExamId;

    public TalebElmApiFactory()
        : this(loginRateLimitPermit: 1_000)
    {
    }

    protected TalebElmApiFactory(int loginRateLimitPermit)
    {
        _loginRateLimitPermit = loginRateLimitPermit;
        _connectionString =
            $"Data Source=file:talebelm-tests-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    /// <summary>
    /// A published Track with two Modules, seeded when the host is created.
    /// </summary>
    public Guid PublishedTrackId => _publishedTrackId;

    /// <summary>
    /// A draft Track with one Module, seeded when the host is created.
    /// </summary>
    public Guid DraftTrackId => _draftTrackId;

    /// <summary>The first Module of the published Track, unlocked for <see cref="StudentId"/>.</summary>
    public Guid UnlockedModuleId => _unlockedModuleId;

    /// <summary>The second Module of the published Track, locked for <see cref="StudentId"/>.</summary>
    public Guid LockedModuleId => _lockedModuleId;

    /// <summary>The only Module of the draft Track.</summary>
    public Guid DraftModuleId => _draftModuleId;

    /// <summary>The first lesson of <see cref="UnlockedModuleId"/>, by order.</summary>
    public Guid FirstLessonId => _firstLessonId;

    /// <summary>The second lesson of <see cref="UnlockedModuleId"/>, by order.</summary>
    public Guid SecondLessonId => _secondLessonId;

    /// <summary>A lesson inside <see cref="LockedModuleId"/>.</summary>
    public Guid LockedLessonId => _lockedLessonId;

    /// <summary>A lesson inside <see cref="DraftModuleId"/>.</summary>
    public Guid DraftLessonId => _draftLessonId;

    /// <summary>A Student enrolled in the published Track.</summary>
    public Guid StudentId => _studentId;

    /// <summary>The exam of <see cref="UnlockedModuleId"/>.</summary>
    public Guid UnlockedExamId => _unlockedExamId;

    /// <summary>The exam of <see cref="LockedModuleId"/>.</summary>
    public Guid LockedExamId => _lockedExamId;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TalebElm", _connectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Jwt:Issuer", JwtIssuer);
        builder.UseSetting("Jwt:Audience", JwtAudience);
        builder.UseSetting("Jwt:AccessTokenMinutes", "60");
        builder.UseSetting("Jwt:ClockSkewSeconds", "0");
        builder.UseSetting(
            "LoginRateLimit:PermitLimit",
            _loginRateLimitPermit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("LoginRateLimit:WindowSeconds", "60");
        builder.ConfigureServices(services =>
            services.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>());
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
        var unlockedModule = new Module
        {
            Track = track,
            Title = "Module 1",
            Summary = "First module",
            Order = 1
        };
        var lockedModule = new Module
        {
            Track = track,
            Title = "Module 2",
            Summary = "Second module",
            Order = 2
        };
        db.Modules.AddRange(unlockedModule, lockedModule);

        var draftTrack = new Track
        {
            Name = "Draft track",
            Description = "Draft track",
            Status = TrackStatus.Draft
        };
        db.Tracks.Add(draftTrack);
        var draftModule = new Module
        {
            Track = draftTrack,
            Title = "Draft module",
            Summary = "First module",
            Order = 1
        };
        db.Modules.Add(draftModule);

        var firstLesson = new Lesson
        {
            Module = unlockedModule,
            Title = "Lesson 1",
            Content = "First lesson",
            Order = 1
        };
        var secondLesson = new Lesson
        {
            Module = unlockedModule,
            Title = "Lesson 2",
            Content = "Second lesson",
            Order = 2
        };
        var lockedLesson = new Lesson
        {
            Module = lockedModule,
            Title = "Locked lesson",
            Content = "Locked lesson",
            Order = 1
        };
        var draftLesson = new Lesson
        {
            Module = draftModule,
            Title = "Draft lesson",
            Content = "Draft lesson",
            Order = 1
        };
        db.Lessons.AddRange(firstLesson, secondLesson, lockedLesson, draftLesson);

        var unlockedExam = new Exam
        {
            Module = unlockedModule,
            Title = "Module 1 exam",
            PassThreshold = 70,
            Questions =
            {
                new ExamQuestion
                {
                    Prompt = "2 + 2?",
                    Order = 1,
                    Points = 10,
                    Options =
                    {
                        new ExamOption { Text = "4", IsCorrect = true },
                        new ExamOption { Text = "5", IsCorrect = false }
                    }
                }
            }
        };
        var lockedExam = new Exam
        {
            Module = lockedModule,
            Title = "Module 2 exam",
            PassThreshold = 70,
            Questions =
            {
                new ExamQuestion
                {
                    Prompt = "3 + 3?",
                    Order = 1,
                    Points = 10,
                    Options =
                    {
                        new ExamOption { Text = "6", IsCorrect = true },
                        new ExamOption { Text = "7", IsCorrect = false }
                    }
                }
            }
        };
        db.Exams.AddRange(unlockedExam, lockedExam);

        var student = new User
        {
            Name = "Student",
            Email = "student@example.test",
            PasswordHash = "not-a-real-hash",
            Role = UserRole.Student
        };
        db.Users.Add(student);
        db.TrackEnrollments.Add(new TrackEnrollment
        {
            User = student,
            Track = track,
            EnrolledAt = DateTimeOffset.UtcNow
        });
        db.UserProgresses.Add(new UserProgress
        {
            User = student,
            Module = unlockedModule,
            TrackId = track.Id,
            IsUnlocked = true
        });
        db.UserProgresses.Add(new UserProgress
        {
            User = student,
            Module = lockedModule,
            TrackId = track.Id,
            IsUnlocked = false
        });
        db.SaveChanges();

        _publishedTrackId = track.Id;
        _draftTrackId = draftTrack.Id;
        _unlockedModuleId = unlockedModule.Id;
        _lockedModuleId = lockedModule.Id;
        _draftModuleId = draftModule.Id;
        _firstLessonId = firstLesson.Id;
        _secondLessonId = secondLesson.Id;
        _lockedLessonId = lockedLesson.Id;
        _draftLessonId = draftLesson.Id;
        _studentId = student.Id;
        _unlockedExamId = unlockedExam.Id;
        _lockedExamId = lockedExam.Id;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _keepAlive.Dispose();
    }
}

internal sealed class TestRemoteIpStartupFilter : IStartupFilter
{
    public const string RemoteIpHeaderName = "X-Test-Remote-IP";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                var remoteIpValue = context.Request.Headers.TryGetValue(RemoteIpHeaderName, out var values)
                    ? values.FirstOrDefault()
                    : null;

                if (IPAddress.TryParse(remoteIpValue, out var remoteIp))
                    context.Connection.RemoteIpAddress = remoteIp;

                await nextMiddleware();
            });

            next(app);
        };
}
