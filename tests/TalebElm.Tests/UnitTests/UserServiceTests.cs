using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;
using FluentValidationException = FluentValidation.ValidationException;

namespace TalebElm.Tests.UnitTests;

public class UserServiceTests
{
    [Fact]
    public async Task GetAllAsync_WhenUsersExist_ReturnsUserResponses()
    {
        var users = new List<User>
        {
            new() { Id = Guid.NewGuid(), Name = "Ada", Email = "ada@test.com" },
            new() { Id = Guid.NewGuid(), Name = "Bob", Email = "bob@test.com" }
        };

        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(repository => repository.GetAllAsync()).ReturnsAsync(users);
        unitOfWork.Setup(unit => unit.Users).Returns(userRepository.Object);

        var service = new UserService(unitOfWork.Object);

        var result = await service.GetAllAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal("Ada", result[0].Name);
        Assert.Equal("bob@test.com", result[1].Email);
    }

    [Fact]
    public async Task CreateAsync_StoresUserAndReturnsResponse()
    {
        var request = new CreateUserRequest("Charlie", "charlie@test.com");

        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(repository => repository.AddAsync(It.IsAny<User>()))
            .Returns(Task.CompletedTask);
        unitOfWork.Setup(unit => unit.Users).Returns(userRepository.Object);
        unitOfWork.Setup(unit => unit.SaveChangesAsync()).ReturnsAsync(1);

        var service = new UserService(unitOfWork.Object);

        var result = await service.CreateAsync(request);

        Assert.Equal(request.Name, result.Name);
        Assert.Equal(request.Email, result.Email);
        userRepository.Verify(repository => repository.AddAsync(It.IsAny<User>()), Times.Once);
        unitOfWork.Verify(unit => unit.SaveChangesAsync(), Times.Once);
    }
    [Fact]
    public async Task GetAllAsync_ForwardsCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(r => r.GetAllAsync(cts.Token)).ReturnsAsync([]);
        unitOfWork.Setup(u => u.Users).Returns(userRepository.Object);

        var service = new UserService(unitOfWork.Object);

        await service.GetAllAsync(cts.Token);

        userRepository.Verify(r => r.GetAllAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ForwardsCancellationTokenToRepositoryAndUnitOfWork()
    {
        using var cts = new CancellationTokenSource();
        var request = new CreateUserRequest("Charlie", "charlie@test.com");

        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(r => r.AddAsync(It.IsAny<User>(), cts.Token)).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.Users).Returns(userRepository.Object);
        unitOfWork.Setup(u => u.SaveChangesAsync(cts.Token)).ReturnsAsync(1);

        var service = new UserService(unitOfWork.Object);

        await service.CreateAsync(request, cts.Token);

        userRepository.Verify(r => r.AddAsync(It.IsAny<User>(), cts.Token), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task AdminCreateAsync_HashesPasswordAndNormalizesEmail()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.HashPassword("Secret123")).Returns("PBKDF2_HASHED");
        userRepository.Setup(r => r.ExistsByEmailAsync("admin@example.com", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        User? added = null;
        userRepository.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => added = u)
            .Returns(Task.CompletedTask);
        unitOfWork.SetupGet(u => u.Users).Returns(userRepository.Object);

        var service = new UserService(
            unitOfWork.Object,
            hasher.Object,
            new AdminCreateUserRequestValidator(),
            new UpdateUserRequestValidator());

        var result = await service.AdminCreateAsync(
            new AdminCreateUserRequest("  New Admin  ", "Admin@Example.com", "Secret123", (int)UserRole.Admin));

        Assert.NotNull(added);
        Assert.Equal("New Admin", result.Name);
        Assert.Equal("admin@example.com", result.Email);
        Assert.Equal((int)UserRole.Admin, result.Role);
        Assert.Equal("PBKDF2_HASHED", added!.PasswordHash);
        Assert.NotEqual("Secret123", added.PasswordHash);
        hasher.Verify(h => h.HashPassword("Secret123"), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminCreateAsync_DuplicateEmail_ThrowsConflictException()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(r => r.ExistsByEmailAsync("dup@example.com", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        unitOfWork.SetupGet(u => u.Users).Returns(userRepository.Object);

        var service = new UserService(unitOfWork.Object);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.AdminCreateAsync(new AdminCreateUserRequest("Dup", "DUP@example.com", "Secret123", (int)UserRole.Student)));
    }

    [Fact]
    public async Task AdminCreateAsync_WeakPassword_ThrowsFluentValidationException()
    {
        var service = new UserService(Mock.Of<IUnitOfWork>());

        await Assert.ThrowsAsync<FluentValidationException>(() =>
            service.AdminCreateAsync(new AdminCreateUserRequest("User", "user@example.com", "short", (int)UserRole.Student)));
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task GetPagedAsync_InvalidPaging_ThrowsDomainValidationException(int page, int pageSize)
    {
        var service = new UserService(Mock.Of<IUnitOfWork>());

        await Assert.ThrowsAsync<DomainValidationException>(() => service.GetPagedAsync(page, pageSize));
    }

    [Fact]
    public async Task GetByIdAsync_MissingUser_ThrowsNotFoundException()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        userRepository.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        unitOfWork.SetupGet(u => u.Users).Returns(userRepository.Object);

        var service = new UserService(unitOfWork.Object);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(Guid.NewGuid()));
    }
}
