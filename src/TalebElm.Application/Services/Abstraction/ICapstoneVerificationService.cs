using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface ICapstoneVerificationService
{
    Task<MilestoneVerificationResponse> VerifyMilestoneAsync(
        Guid userId, Guid milestoneId, string repositoryName, string repositoryUrl,
        CancellationToken ct = default);
}
