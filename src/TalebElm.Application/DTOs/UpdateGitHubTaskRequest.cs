namespace TalebElm.Application.DTOs;

public record UpdateGitHubTaskRequest(
    string TemplateRepository,
    string WorkflowFileName,
    int? MinPassingTests = null);
