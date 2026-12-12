using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IModuleProblemService
{
    Task<IReadOnlyList<ModuleProblemResponse>> GetForModuleAsync(
        Guid moduleId,
        Guid userId,
        CancellationToken ct = default);
}
