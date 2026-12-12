using FluentValidation;
using TalebElm.Application.DTOs;

namespace TalebElm.Application.Validators;

public class CreateGitHubTaskRequestValidator : AbstractValidator<CreateGitHubTaskRequest>
{
    public CreateGitHubTaskRequestValidator()
    {
        RuleFor(request => request.TemplateRepository)
            .NotEmpty().WithMessage("TemplateRepository is required.")
            .Must(value => !string.IsNullOrWhiteSpace(value)).WithMessage("TemplateRepository must not be blank.")
            .MaximumLength(200).WithMessage("TemplateRepository must not exceed 200 characters.");

        RuleFor(request => request.WorkflowFileName)
            .NotEmpty().WithMessage("WorkflowFileName is required.")
            .Must(value => !string.IsNullOrWhiteSpace(value)).WithMessage("WorkflowFileName must not be blank.")
            .MaximumLength(200).WithMessage("WorkflowFileName must not exceed 200 characters.");

        RuleFor(request => request.MinPassingTests)
            .GreaterThan(0)
            .When(request => request.MinPassingTests.HasValue)
            .WithMessage("MinPassingTests must be greater than 0 when provided.");
    }
}
