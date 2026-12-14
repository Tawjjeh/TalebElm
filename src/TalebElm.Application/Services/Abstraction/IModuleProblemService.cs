using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IModuleProblemService
{
    Task<IReadOnlyList<ModuleProblemResponse>> GetForLearnerAsync(Guid userId, Guid moduleId, CancellationToken ct = default);
}
