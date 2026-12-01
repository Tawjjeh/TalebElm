namespace TalebElm.Domain.Entities;

public class UserMilestoneProgress : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid MilestoneId { get; set; }
    public bool IsCompleted { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? RepositoryUrl { get; set; }
    public string? HeadCommitSha { get; set; }

    public User User { get; set; } = default!;
    public ProjectMilestone Milestone { get; set; } = default!;
}
