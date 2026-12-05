using System;
using Moq;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class UserProgressRepositoryTests : SqliteTestBase
{
    private readonly UserProgressRepository _repository;
    public UserProgressRepositoryTests() => _repository = new UserProgressRepository(DbContext);

    [Fact]
    public async Task GetByUserAndModuleAsync_WhenMissing_ReturnsNull()
    {
        var result = await _repository.GetByUserAndModuleAsync(Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByUserAndTrackAsync_ShouldIsolateUsers()
    {
        var track = new Track
        {
            Id = Guid.NewGuid(),
            Name = "Backend",
            Description = "Backend track"
        };

        DbContext.Tracks.Add(track);
        await SaveChangesAsync();
        var module = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Order = 1, Title = "Module 1" };
        await DbContext.Modules.AddAsync(module);

        var user = new User { Id = Guid.NewGuid(), Name = "User A", Email = "a@test.com", PasswordHash = "hash-a", JoinedAt = DateTime.UtcNow };
        var userBEntity = new User { Id = Guid.NewGuid(), Name = "User B", Email = "b@test.com", PasswordHash = "hash-b", JoinedAt = DateTime.UtcNow };
        await DbContext.Users.AddRangeAsync(user, userBEntity);
        DbContext.TrackEnrollments.AddRange(
            new TrackEnrollment { UserId = user.Id, TrackId = track.Id },
            new TrackEnrollment { UserId = userBEntity.Id, TrackId = track.Id });
        await DbContext.SaveChangesAsync();

        var userA = user.Id;
        var userB = userBEntity.Id;

        await _repository.AddAsync(new UserProgress { UserId = userA, ModuleId = module.Id, TrackId = track.Id, Score = 100 });
        await _repository.AddAsync(new UserProgress { UserId = userB, ModuleId = module.Id, TrackId = track.Id, Score = 50 });
        await DbContext.SaveChangesAsync();

        var result = await _repository.GetByUserAndTrackAsync(userA, track.Id);

        Assert.Single(result);
        Assert.Equal(userA, result[0].UserId);
        Assert.Equal(100, result[0].Score);
    }

    [Fact]
    public async Task GetByUserAndTrackAsync_ShouldOrderByModuleOrderAscending()
    {
        var track = new Track
        {
            Id = Guid.NewGuid(),
            Name = "Backend",
            Description = "Backend track"
        };
        DbContext.Tracks.Add(track);
        await SaveChangesAsync();

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test User",
            Email = "testuser@test.com",
            PasswordHash = "test-hash",
            JoinedAt = DateTime.UtcNow
        };

        DbContext.Users.Add(user);
        DbContext.TrackEnrollments.Add(new TrackEnrollment { UserId = user.Id, TrackId = track.Id });
        await SaveChangesAsync();


        var m1 = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Order = 1, Title = "M1" };
        var m2 = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Order = 2, Title = "M2" };
        var m3 = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Order = 3, Title = "M3" };
        await DbContext.Modules.AddRangeAsync(m1, m2, m3);

        await _repository.AddAsync(new UserProgress { UserId = user.Id, ModuleId = m3.Id, TrackId = track.Id });
        await _repository.AddAsync(new UserProgress { UserId = user.Id, ModuleId = m1.Id, TrackId = track.Id });
        await _repository.AddAsync(new UserProgress { UserId = user.Id, ModuleId = m2.Id, TrackId = track.Id });
        await DbContext.SaveChangesAsync();

        var result = await _repository.GetByUserAndTrackAsync(user.Id, track.Id);

        Assert.Equal(3, result.Count);
        Assert.Equal(m1.Id, result[0].ModuleId);
        Assert.Equal(m2.Id, result[1].ModuleId);
        Assert.Equal(m3.Id, result[2].ModuleId);
    }

    [Fact]
    public async Task Update_ShouldPersistChanges_WhenEntityIsTracked()
    {
        var track = new Track { Id = Guid.NewGuid(), Name = "Backend", Description = "Backend track" };
        var module = new Module { Id = Guid.NewGuid(), TrackId = track.Id, Title = "M1", Order = 1 };
        var user = new User { Id = Guid.NewGuid(), Name = "Learner", Email = "learner@test.com", PasswordHash = "hash", JoinedAt = DateTime.UtcNow };
        DbContext.Tracks.Add(track);
        DbContext.Modules.Add(module);
        DbContext.Users.Add(user);
        DbContext.TrackEnrollments.Add(new TrackEnrollment { UserId = user.Id, TrackId = track.Id });
        await DbContext.SaveChangesAsync();


        var moduleId = module.Id;
        var progress = new UserProgress { UserId = user.Id, ModuleId = moduleId, TrackId = track.Id, Score = 40, PassedExam = false };

        await _repository.AddAsync(progress);
        await DbContext.SaveChangesAsync();

        var tracked = await _repository.GetByUserAndModuleAsync(user.Id, moduleId);
        Assert.NotNull(tracked);

        tracked.Score = 95;
        tracked.PassedExam = true;
        await DbContext.SaveChangesAsync();

        var updated = await _repository.GetByUserAndModuleAsync(user.Id, moduleId);
        Assert.NotNull(updated);
        Assert.Equal(95, updated.Score);
        Assert.True(updated.PassedExam);
    }

    [Fact]
    public async Task GetMyProgressAsync_ShouldReturnOnlyUserProgressInModuleOrder()
    {
        var track = new Track
        {
            Id = Guid.NewGuid(),
            Name = "Backend",
            Description = "Backend track"
        };

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Student A",
            Email = "student-a@test.com",
            PasswordHash = "hash-a",
            JoinedAt = DateTime.UtcNow
        };

        var otherUser = new User
        {
            Id = Guid.NewGuid(),
            Name = "Student B",
            Email = "student-b@test.com",
            PasswordHash = "hash-b",
            JoinedAt = DateTime.UtcNow
        };

        var m1 = new Module
        {
            Id = Guid.NewGuid(),
            TrackId = track.Id,
            Order = 1,
            Title = "M1"
        };

        var m2 = new Module
        {
            Id = Guid.NewGuid(),
            TrackId = track.Id,
            Order = 2,
            Title = "M2"
        };

        var m3 = new Module
        {
            Id = Guid.NewGuid(),
            TrackId = track.Id,
            Order = 3,
            Title = "M3"
        };

        DbContext.Tracks.Add(track);
        DbContext.Users.AddRange(user, otherUser);
        DbContext.Modules.AddRange(m1, m2, m3);
        DbContext.TrackEnrollments.AddRange(
            new TrackEnrollment
            {
                UserId = user.Id,
                TrackId = track.Id,
                EnrolledAt = DateTimeOffset.UtcNow
            },
            new TrackEnrollment
            {
                UserId = otherUser.Id,
                TrackId = track.Id,
                EnrolledAt = DateTimeOffset.UtcNow
            });

        await DbContext.SaveChangesAsync();

        await _repository.AddAsync(new UserProgress
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            UserId = user.Id,
            ModuleId = m3.Id,
            TrackId = track.Id,
            Score = 30
        });

        await _repository.AddAsync(new UserProgress
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            UserId = user.Id,
            ModuleId = m1.Id,
            TrackId = track.Id,
            Score = 10
        });

        await _repository.AddAsync(new UserProgress
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000003"),
            UserId = user.Id,
            ModuleId = m2.Id,
            TrackId = track.Id,
            Score = 20
        });

        await _repository.AddAsync(new UserProgress
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000004"),
            UserId = otherUser.Id,
            ModuleId = m1.Id,
            TrackId = track.Id,
            Score = 99
        });

        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var unitOfWork = new Mock<IUnitOfWork>();

        unitOfWork.Setup(u => u.UserProgresses)
            .Returns(_repository);

        var problemRepository = new Mock<IModuleProblemRepository>();
        problemRepository.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ModuleProblem>());
        var completionRepository = new Mock<IUserProblemCompletionRepository>();
        completionRepository.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UserProblemCompletion>());

        unitOfWork.Setup(u => u.ModuleProblems).Returns(problemRepository.Object);
        unitOfWork.Setup(u => u.UserProblemCompletions).Returns(completionRepository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetMyProgressAsync(user.Id);

        Assert.Equal(
            new[] { m1.Id, m2.Id, m3.Id },
            result.Select(p => p.ModuleId).ToArray());

        Assert.Equal(
            new[] { 10, 20, 30 },
            result.Select(p => p.Score).ToArray());
    }

}
