using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record MilestoneVerificationResponse(Guid MilestoneId, bool Passed, VerificationFailureReason Reason);
