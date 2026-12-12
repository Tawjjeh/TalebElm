namespace TalebElm.Application.DTOs;

public record CreateGitHubTaskRequest(
    string TemplateRepository,
    string WorkflowFileName = "test.yml",
    int? MinPassingTests = null);
