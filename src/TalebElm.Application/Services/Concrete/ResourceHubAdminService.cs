using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;
using FluentValidationException = FluentValidation.ValidationException;

namespace TalebElm.Application.Services.Concrete;

public sealed class ResourceHubAdminService(
    IUnitOfWork unitOfWork,
    IValidator<CreateResourceRequest> createResourceValidator,
    IValidator<UpdateResourceRequest> updateResourceValidator,
    IValidator<UpdateResourceStatusRequest> updateStatusValidator,
    IValidator<CreateTechnologyRequest> createTechnologyValidator,
    IValidator<UpdateTechnologyRequest> updateTechnologyValidator) : IResourceHubAdminService
{
    private const int MaxTechnologyDepth = 3;

    public async Task<ResourceResponse> CreateResourceAsync(
        CreateResourceRequest request,
        Guid? createdByUserId = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await ValidateAsync(createResourceValidator, request, ct);

        if (request.TechnologyId is not null)
        {
            var technology = await unitOfWork.Technologies.GetByIdAsync(request.TechnologyId.Value, ct);
            if (technology is null)
                throw new NotFoundException($"Technology '{request.TechnologyId.Value}' was not found.");
        }

        Guid? verifiedCreatorId = null;
        if (createdByUserId is not null)
        {
            var creator = await unitOfWork.Users.GetByIdAsync(createdByUserId.Value, ct);
            if (creator is not null)
                verifiedCreatorId = creator.Id;
        }

        var resource = new Resource
        {
            TechnologyId = request.TechnologyId,
            Title = request.Title.Trim(),
            Description = NormalizeOptional(request.Description),
            Kind = (ResourceKind)request.Kind,
            Url = NormalizeOptional(request.Url),
            Citation = NormalizeOptional(request.Citation),
            Language = request.Language.Trim().ToLowerInvariant(),
            Level = (ResourceLevel)request.Level,
            IsPaid = request.IsPaid,
            Status = ResourceStatus.Approved,
            ConsecutiveFailureCount = 0,
            CreatedByUserId = verifiedCreatorId
        };

        await unitOfWork.Resources.AddAsync(resource, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResourceResponse(resource);
    }

    public async Task<ResourceResponse> UpdateResourceAsync(
        Guid id,
        UpdateResourceRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await ValidateAsync(updateResourceValidator, request, ct);

        var resource = await unitOfWork.Resources.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Resource '{id}' was not found.");

        if (request.TechnologyId is not null)
        {
            var technology = await unitOfWork.Technologies.GetByIdAsync(request.TechnologyId.Value, ct);
            if (technology is null)
                throw new NotFoundException($"Technology '{request.TechnologyId.Value}' was not found.");
        }

        var normalizedUrl = NormalizeOptional(request.Url);
        if (!string.Equals(resource.Url, normalizedUrl, StringComparison.Ordinal))
            resource.ConsecutiveFailureCount = 0;

        resource.TechnologyId = request.TechnologyId;
        resource.Title = request.Title.Trim();
        resource.Description = NormalizeOptional(request.Description);
        resource.Kind = (ResourceKind)request.Kind;
        resource.Url = normalizedUrl;
        resource.Citation = NormalizeOptional(request.Citation);
        resource.Language = request.Language.Trim().ToLowerInvariant();
        resource.Level = (ResourceLevel)request.Level;
        resource.IsPaid = request.IsPaid;

        await unitOfWork.SaveChangesAsync(ct);

        return ToResourceResponse(resource);
    }

    public async Task<ResourceResponse> UpdateResourceStatusAsync(
        Guid id,
        UpdateResourceStatusRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await ValidateAsync(updateStatusValidator, request, ct);

        var resource = await unitOfWork.Resources.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Resource '{id}' was not found.");

        var nextStatus = (ResourceStatus)request.Status;
        resource.Status = nextStatus;

        if (nextStatus == ResourceStatus.Approved)
            resource.ConsecutiveFailureCount = 0;

        await unitOfWork.SaveChangesAsync(ct);

        return ToResourceResponse(resource);
    }

    public async Task DeleteResourceAsync(Guid id, CancellationToken ct = default)
    {
        var resource = await unitOfWork.Resources.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Resource '{id}' was not found.");

        unitOfWork.Resources.Remove(resource);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<TechnologyResponse> CreateTechnologyAsync(
        CreateTechnologyRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await ValidateAsync(createTechnologyValidator, request, ct);

        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();

        if (request.ParentId is not null)
            await EnsureValidParentAsync(request.ParentId.Value, selfId: null, ct);

        await EnsureUniqueSlugAndOrderAsync(request.ParentId, normalizedSlug, request.Order, excludeId: null, ct);

        var technology = new Technology
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            Slug = normalizedSlug,
            Description = NormalizeOptional(request.Description),
            Kind = (TechnologyKind)request.Kind,
            Order = request.Order
        };

        await unitOfWork.Technologies.AddAsync(technology, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToTechnologyResponse(technology);
    }

    public async Task<TechnologyResponse> UpdateTechnologyAsync(
        Guid id,
        UpdateTechnologyRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await ValidateAsync(updateTechnologyValidator, request, ct);

        var technology = await unitOfWork.Technologies.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Technology '{id}' was not found.");

        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();

        if (request.ParentId is not null)
        {
            if (request.ParentId.Value == id)
                throw new DomainValidationException("A technology cannot be its own parent.");

            var parentDepth = await EnsureValidParentAsync(request.ParentId.Value, selfId: id, ct);
            var subtreeHeight = await GetSubtreeHeightAsync(id, ct);
            if (parentDepth + subtreeHeight > MaxTechnologyDepth)
                throw new DomainValidationException(
                    $"Moving this technology would exceed the maximum hierarchy depth of {MaxTechnologyDepth}.");
        }

        await EnsureUniqueSlugAndOrderAsync(request.ParentId, normalizedSlug, request.Order, excludeId: id, ct);

        technology.ParentId = request.ParentId;
        technology.Name = request.Name.Trim();
        technology.Slug = normalizedSlug;
        technology.Description = NormalizeOptional(request.Description);
        technology.Kind = (TechnologyKind)request.Kind;
        technology.Order = request.Order;

        await unitOfWork.SaveChangesAsync(ct);

        return ToTechnologyResponse(technology);
    }

    public async Task DeleteTechnologyAsync(Guid id, CancellationToken ct = default)
    {
        var technology = await unitOfWork.Technologies.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Technology '{id}' was not found.");

        if (await unitOfWork.Technologies.HasChildrenAsync(id, ct))
            throw new ConflictException("Technology cannot be deleted while it still has child technologies.");

        unitOfWork.Technologies.Remove(technology);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<int> EnsureValidParentAsync(Guid parentId, Guid? selfId, CancellationToken ct)
    {
        var parent = await unitOfWork.Technologies.GetByIdAsync(parentId, ct)
            ?? throw new NotFoundException($"Parent technology '{parentId}' was not found.");

        var depth = 1;
        var current = parent;
        while (current.ParentId is not null)
        {
            if (selfId is not null && current.ParentId.Value == selfId.Value)
                throw new DomainValidationException("Technology hierarchy cannot contain a cycle.");

            current = await unitOfWork.Technologies.GetByIdAsync(current.ParentId.Value, ct)
                ?? throw new NotFoundException($"Parent technology '{current.ParentId.Value}' was not found.");

            depth++;
            if (depth > MaxTechnologyDepth)
                break;
        }

        if (depth >= MaxTechnologyDepth)
            throw new DomainValidationException(
                $"Technology hierarchy cannot exceed {MaxTechnologyDepth} levels.");

        return depth;
    }

    private async Task<int> GetSubtreeHeightAsync(Guid id, CancellationToken ct)
    {
        var children = await unitOfWork.Technologies.GetByParentIdAsync(id, ct);
        if (children.Count == 0)
            return 1;

        var maxChildHeight = 0;
        foreach (var child in children)
        {
            var childHeight = await GetSubtreeHeightAsync(child.Id, ct);
            if (childHeight > maxChildHeight)
                maxChildHeight = childHeight;
        }

        return 1 + maxChildHeight;
    }

    private async Task EnsureUniqueSlugAndOrderAsync(
        Guid? parentId,
        string slug,
        int order,
        Guid? excludeId,
        CancellationToken ct)
    {
        if (await unitOfWork.Technologies.ExistsSlugAsync(parentId, slug, excludeId, ct))
            throw new ConflictException($"A technology with slug '{slug}' already exists under this parent.");

        if (await unitOfWork.Technologies.ExistsOrderAsync(parentId, order, excludeId, ct))
            throw new ConflictException($"A technology with order '{order}' already exists under this parent.");
    }

    private static async Task ValidateAsync<T>(
        IValidator<T> validator,
        T request,
        CancellationToken ct)
    {
        var result = await validator.ValidateAsync(request, ct);
        if (!result.IsValid)
            throw new FluentValidationException(result.Errors);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ResourceResponse ToResourceResponse(Resource resource)
        => new(
            resource.Id,
            resource.TechnologyId,
            resource.Title,
            (int)resource.Kind,
            resource.Url,
            resource.Citation,
            resource.Language,
            (int)resource.Level,
            resource.IsPaid,
            (int)resource.Status);

    private static TechnologyResponse ToTechnologyResponse(Technology technology)
        => new(
            technology.Id,
            technology.ParentId,
            technology.Name,
            technology.Slug,
            technology.Description,
            (int)technology.Kind,
            technology.Order);
}
