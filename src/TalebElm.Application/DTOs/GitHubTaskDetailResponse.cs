namespace TalebElm.Application.DTOs;

public record GitHubTaskDetailResponse(
    Guid Id,
    string TemplateRepository,
    string WorkflowFileName,
    int? MinPassingTests,
    DateTimeOffset CreatedAt,
    IReadOnlyList<TaskVersionResponse> Versions);
