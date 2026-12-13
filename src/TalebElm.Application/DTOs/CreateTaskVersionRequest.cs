using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record CreateTaskVersionRequest(
    string VersionTag,
    string CommitSha,
    string WorkflowFileSha,
    string TestTreeSha,
    TaskVersionStatus Status = TaskVersionStatus.Active);
