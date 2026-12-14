using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public sealed record AdminModuleProblemResponse(
    Guid Id,
    Guid ModuleId,
    string Title,
    ProblemKind Kind,
    string ExternalIdentifier,
    Guid? GitHubTaskId,
    int Order,
    bool IsRequired,
    int? Rating);
