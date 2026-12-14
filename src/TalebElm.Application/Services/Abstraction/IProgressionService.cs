namespace TalebElm.Application.Services.Abstraction;

public interface IProgressionService
{
    Task<bool> TryUnlockNextModuleAsync(Guid userId, Guid moduleId, CancellationToken ct = default);
}
