namespace TalebElm.Application.DTOs;

public record GitHubTaskResponse(
    Guid Id,
    string TemplateRepository,
    string WorkflowFileName,
    int? MinPassingTests,
    DateTimeOffset CreatedAt);
