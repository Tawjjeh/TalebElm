namespace TalebElm.Application.DTOs;

public record UpdateResourceRequest(
    Guid? TechnologyId,
    string Title,
    int Kind,
    string? Url,
    string? Citation,
    string Language,
    int Level,
    bool IsPaid,
    string? Description = null);
