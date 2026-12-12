using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

public record UpdateTaskVersionRequest(
    string VersionTag,
    string CommitSha,
    string WorkflowFileSha,
    string TestTreeSha,
    TaskVersionStatus Status);
