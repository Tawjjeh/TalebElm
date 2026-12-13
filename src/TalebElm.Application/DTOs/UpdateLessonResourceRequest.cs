using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record UpdateLessonResourceRequest(
    string Title,
    LessonResourceKind Kind,
    string? Url,
    string? Citation,
    int Order,
    string? Note = null);
