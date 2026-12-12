using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IResourceHubAdminService
{
    Task<ResourceResponse> CreateResourceAsync(
        CreateResourceRequest request,
        Guid? createdByUserId = null,
        CancellationToken ct = default);

    Task<ResourceResponse> UpdateResourceAsync(
        Guid id,
        UpdateResourceRequest request,
        CancellationToken ct = default);

    Task<ResourceResponse> UpdateResourceStatusAsync(
        Guid id,
        UpdateResourceStatusRequest request,
        CancellationToken ct = default);

    Task DeleteResourceAsync(Guid id, CancellationToken ct = default);

    Task<TechnologyResponse> CreateTechnologyAsync(
        CreateTechnologyRequest request,
        CancellationToken ct = default);

    Task<TechnologyResponse> UpdateTechnologyAsync(
        Guid id,
        UpdateTechnologyRequest request,
        CancellationToken ct = default);

    Task DeleteTechnologyAsync(Guid id, CancellationToken ct = default);
}
