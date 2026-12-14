namespace TalebElm.Application.DTOs;

public record UpdateTechnologyRequest(
    Guid? ParentId,
    string Name,
    string Slug,
    string? Description,
    int Kind,
    int Order);
