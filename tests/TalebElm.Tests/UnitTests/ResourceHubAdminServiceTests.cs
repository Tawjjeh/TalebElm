using FluentValidation;
using Moq;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;
using FluentValidationException = FluentValidation.ValidationException;

namespace TalebElm.Tests.UnitTests;

public class ResourceHubAdminServiceTests
{
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IResourceRepository> _resources = new();
    private readonly Mock<ITechnologyRepository> _technologies = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly ResourceHubAdminService _service;

    public ResourceHubAdminServiceTests()
    {
        _unitOfWork.SetupGet(u => u.Resources).Returns(_resources.Object);
        _unitOfWork.SetupGet(u => u.Technologies).Returns(_technologies.Object);
        _unitOfWork.SetupGet(u => u.Users).Returns(_users.Object);

        _service = new ResourceHubAdminService(
            _unitOfWork.Object,
            new CreateResourceRequestValidator(),
            new UpdateResourceRequestValidator(),
            new UpdateResourceStatusRequestValidator(),
            new CreateTechnologyRequestValidator(),
            new UpdateTechnologyRequestValidator());
    }

    [Fact]
    public async Task CreateResourceAsync_ValidRequest_PersistsApprovedResourceAndNormalizesFields()
    {
        var techId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        _technologies.Setup(t => t.GetByIdAsync(techId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Technology { Id = techId, Name = "C#", Slug = "csharp", Order = 1 });
        _users.Setup(u => u.GetByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = adminId, Role = UserRole.Admin });

        Resource? added = null;
        _resources.Setup(r => r.AddAsync(It.IsAny<Resource>(), It.IsAny<CancellationToken>()))
            .Callback<Resource, CancellationToken>((r, _) => added = r)
            .Returns(Task.CompletedTask);

        var request = new CreateResourceRequest(
            techId,
            "  ASP.NET Core Docs  ",
            (int)ResourceKind.Documentation,
            "  https://learn.microsoft.com/aspnet/core  ",
            null,
            " EN ",
            (int)ResourceLevel.Intermediate,
            false);

        var response = await _service.CreateResourceAsync(request, adminId);

        Assert.NotNull(added);
        Assert.Equal("ASP.NET Core Docs", response.Title);
        Assert.Equal("https://learn.microsoft.com/aspnet/core", response.Url);
        Assert.Equal("en", response.Language);
        Assert.Equal((int)ResourceStatus.Approved, response.Status);
        Assert.Equal(adminId, added!.CreatedByUserId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("ftp://example.com/file")]
    [InlineData("/relative/path")]
    [InlineData("javascript:alert(1)")]
    public async Task CreateResourceAsync_NonHttpOrRelativeUrl_ThrowsFluentValidationException(string badUrl)
    {
        var request = new CreateResourceRequest(
            null,
            "Guide",
            (int)ResourceKind.Article,
            badUrl,
            null,
            "en",
            (int)ResourceLevel.Beginner,
            false);

        await Assert.ThrowsAsync<FluentValidationException>(() => _service.CreateResourceAsync(request));
    }

    [Fact]
    public async Task CreateResourceAsync_TitleOver200OrLanguageOver10_ThrowsFluentValidationException()
    {
        var request = new CreateResourceRequest(
            null,
            new string('a', 201),
            (int)ResourceKind.Article,
            "https://example.com",
            null,
            new string('e', 11),
            (int)ResourceLevel.Beginner,
            false);

        var ex = await Assert.ThrowsAsync<FluentValidationException>(() => _service.CreateResourceAsync(request));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(CreateResourceRequest.Title));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(CreateResourceRequest.Language));
    }

    [Fact]
    public async Task CreateResourceAsync_MissingUrlAndCitation_ThrowsFluentValidationException()
    {
        var request = new CreateResourceRequest(
            null,
            "No source",
            (int)ResourceKind.Book,
            "   ",
            "   ",
            "en",
            (int)ResourceLevel.Beginner,
            false);

        await Assert.ThrowsAsync<FluentValidationException>(() => _service.CreateResourceAsync(request));
    }

    [Fact]
    public async Task UpdateResourceStatusAsync_WhenApproved_ResetsConsecutiveFailureCount()
    {
        var resource = new Resource
        {
            Id = Guid.NewGuid(),
            Title = "Broken doc",
            Url = "https://example.com",
            Language = "en",
            Kind = ResourceKind.Documentation,
            Level = ResourceLevel.Beginner,
            Status = ResourceStatus.Broken,
            ConsecutiveFailureCount = 3
        };
        _resources.Setup(r => r.GetByIdAsync(resource.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(resource);

        var updated = await _service.UpdateResourceStatusAsync(
            resource.Id,
            new UpdateResourceStatusRequest((int)ResourceStatus.Approved));

        Assert.Equal((int)ResourceStatus.Approved, updated.Status);
        Assert.Equal(0, resource.ConsecutiveFailureCount);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateTechnologyAsync_DuplicateSlug_ThrowsConflictException()
    {
        _technologies.Setup(t => t.ExistsSlugAsync(null, "csharp", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var request = new CreateTechnologyRequest(null, "C#", "CSharp", null, (int)TechnologyKind.Language, 1);

        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateTechnologyAsync(request));
    }

    [Fact]
    public async Task CreateTechnologyAsync_DuplicateOrder_ThrowsConflictException()
    {
        _technologies.Setup(t => t.ExistsSlugAsync(null, "csharp", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _technologies.Setup(t => t.ExistsOrderAsync(null, 1, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var request = new CreateTechnologyRequest(null, "C#", "csharp", null, (int)TechnologyKind.Language, 1);

        await Assert.ThrowsAsync<ConflictException>(() => _service.CreateTechnologyAsync(request));
    }

    [Fact]
    public async Task CreateTechnologyAsync_InvalidLengthOrOrder_ThrowsFluentValidationException()
    {
        var request = new CreateTechnologyRequest(
            null,
            new string('n', 101),
            new string('s', 101),
            null,
            (int)TechnologyKind.Language,
            0);

        var ex = await Assert.ThrowsAsync<FluentValidationException>(() => _service.CreateTechnologyAsync(request));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(CreateTechnologyRequest.Name));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(CreateTechnologyRequest.Slug));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(CreateTechnologyRequest.Order));
    }

    [Fact]
    public async Task UpdateTechnologyAsync_SelfParent_ThrowsDomainValidationException()
    {
        var tech = new Technology { Id = Guid.NewGuid(), Name = "C#", Slug = "csharp", Order = 1, Kind = TechnologyKind.Language };
        _technologies.Setup(t => t.GetByIdAsync(tech.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tech);

        var request = new UpdateTechnologyRequest(tech.Id, "C#", "csharp", null, (int)TechnologyKind.Language, 1);

        await Assert.ThrowsAsync<DomainValidationException>(() => _service.UpdateTechnologyAsync(tech.Id, request));
    }

    [Fact]
    public async Task DeleteTechnologyAsync_WhenHasChildren_ThrowsConflictException()
    {
        var tech = new Technology { Id = Guid.NewGuid(), Name = "C#", Slug = "csharp", Order = 1, Kind = TechnologyKind.Language };
        _technologies.Setup(t => t.GetByIdAsync(tech.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tech);
        _technologies.Setup(t => t.HasChildrenAsync(tech.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteTechnologyAsync(tech.Id));
        _technologies.Verify(t => t.Remove(It.IsAny<Technology>()), Times.Never);
    }
}
