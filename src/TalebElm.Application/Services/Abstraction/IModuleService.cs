
using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IModuleService
{
    Task<IReadOnlyList<ModuleResponse>> GetByTrackAsync(Guid trackId, CancellationToken ct = default);

    Task<ModuleResponse> GetByIdAsync(Guid id,CancellationToken ct = default);

    Task<ModuleResponse> CreateAsync(Guid trackId, CreateModuleRequest request, CancellationToken ct = default);

    Task<ModuleResponse> UpdateAsync(Guid id, UpdateModuleRequest request, CancellationToken ct = default);

    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
