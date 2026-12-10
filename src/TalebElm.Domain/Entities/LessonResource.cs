using TalebElm.Domain.Enums;

namespace TalebElm.Domain.Entities;

public class LessonResource : BaseEntity
{
    public Guid LessonId { get; set; }
    public required Guid ResourceId { get; set; }
    public int Order { get; set; }
    public string? Note { get; set; }
    public Lesson Lesson { get; set; } = null!;
    public Resource Resource { get; set; } = null!;
}
