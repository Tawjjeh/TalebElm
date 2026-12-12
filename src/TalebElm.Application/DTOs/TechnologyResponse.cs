namespace TalebElm.Application.DTOs;

public record TechnologyResponse(
    Guid Id,
    Guid? ParentId,
    string Name,
    string Slug,
    string? Description,
    int Kind,
    int Order);
