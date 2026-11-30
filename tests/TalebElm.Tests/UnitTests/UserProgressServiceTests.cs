using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Tests.UnitTests;

public class UserProgressServiceTests
{
    [Fact]
    public async Task GetMyProgressAsync_FiltersByUser()
    {
        var userId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var rows = new List<UserProgress>
        {
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = false, Score = 0 },
            new() { UserId = otherId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = true, Score = 10 }
        };
        var repository = new Mock<IUserProgressRepository>();

        repository.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(rows);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetMyProgressAsync(userId);

        Assert.Single(result);
        Assert.Equal(rows[0].ModuleId, result[0].ModuleId);
    }

    [Fact]
    public async Task GetByTrackAsync_ReturnsModuleProgressInOrder()
    {
        var userId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var rows = new List<UserProgress>
        {
            new() { UserId = userId, ModuleId = Guid.NewGuid(), IsUnlocked = true, PassedExam = true, Score = 70 }
        };
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAndTrackAsync(userId, trackId, It.IsAny<CancellationToken>())).ReturnsAsync(rows);
        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(trackId, It.IsAny<CancellationToken>())).ReturnsAsync(new Track { Id = trackId });
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        var result = await service.GetByTrackAsync(userId, trackId);

        Assert.Single(result);
        Assert.True(result[0].PassedExam);
    }

    [Fact]
    public async Task GetByTrackAsync_WhenTrackDoesNotExist_ThrowsNotFound()
    {
        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Track?)null);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByTrackAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task GetMyProgressAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult<IReadOnlyList<UserProgress>>(new List<UserProgress>());
            });
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GetMyProgressAsync(Guid.NewGuid(), cts.Token));
    }

    [Fact]
    public async Task GetByTrackAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var trackId = Guid.NewGuid();

        var tracks = new Mock<ITrackRepository>();
        tracks.Setup(t => t.GetByIdAsync(trackId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Track { Id = trackId });

        // The exact token instance must reach the repository; a different
        // token ( CancellationToken.None) leaves this setup unmatched.
        var repository = new Mock<IUserProgressRepository>();
        repository.Setup(r => r.GetByUserAndTrackAsync(It.IsAny<Guid>(), trackId, cts.Token))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.Tracks).Returns(tracks.Object);
        unitOfWork.Setup(u => u.UserProgresses).Returns(repository.Object);

        var service = new UserProgressService(unitOfWork.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GetByTrackAsync(Guid.NewGuid(), trackId, cts.Token));
    }
}
