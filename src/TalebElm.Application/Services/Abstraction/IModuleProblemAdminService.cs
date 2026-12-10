using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IModuleProblemAdminService
{
    Task<IReadOnlyList<AdminModuleProblemResponse>> GetByModuleAsync(Guid moduleId, CancellationToken ct = default);
    Task<AdminModuleProblemResponse> CreateAsync(Guid moduleId, ModuleProblemRequest request, CancellationToken ct = default);
    Task<AdminModuleProblemResponse> UpdateAsync(Guid problemId, ModuleProblemRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid problemId, CancellationToken ct = default);
}
