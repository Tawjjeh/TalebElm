using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record TaskVersionResponse(
    Guid Id,
    Guid GitHubTaskId,
    string VersionTag,
    string CommitSha,
    string WorkflowFileSha,
    string TestTreeSha,
    TaskVersionStatus Status,
    DateTimeOffset CreatedAt);
