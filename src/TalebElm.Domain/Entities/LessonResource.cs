using TalebElm.Domain.Enums;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Domain.Entities;

public class LessonResource : BaseEntity, IOrderedSibling
{
    public Guid LessonId { get; set; }
    public required Guid ResourceId { get; set; }
    public int Order { get; set; }
    public string? Note { get; set; }
    public Lesson Lesson { get; set; } = null!;
    public Resource Resource { get; set; } = null!;
}
