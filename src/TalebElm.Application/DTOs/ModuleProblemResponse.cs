using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

/// <summary>
/// Learner-safe representation of a practice problem assigned to a module.
/// Carries no internal TaskVersion hashes or admin-only metadata.
/// </summary>
public record ModuleProblemResponse(
    Guid Id,
    string Title,
    ProblemKind Kind,
    string ExternalIdentifier,
    int? Rating,
    int Order,
    bool IsRequired,
    bool IsCompleted);
