namespace TalebElm.Application.DTOs;

public record CreateTechnologyRequest(
    Guid? ParentId,
    string Name,
    string Slug,
    string? Description,
    int Kind,
    int Order);
