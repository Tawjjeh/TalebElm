using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record ModuleProblemResponse(Guid Id, string Title, ProblemKind Kind, string ExternalIdentifier, int? Rating, int Order, bool IsRequired, bool IsCompleted);
