using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record CreateLessonResourceRequest(
    string Title,
    LessonResourceKind Kind,
    string? Url,
    string? Citation,
    int Order,
    string? Note = null);
