using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Validators;

public class ModuleProblemRequestValidator : AbstractValidator<ModuleProblemRequest>
{
    public ModuleProblemRequestValidator()
    {
        // Use error codes as messages so tests and clients can rely on them
        RuleFor(p => p.Title)
            .NotEmpty().WithMessage("ModuleProblem.Title.Required")
            .MaximumLength(150).WithMessage("ModuleProblem.Title.TooLong");

        RuleFor(p => p.ExternalIdentifier)
            .NotEmpty().WithMessage("ModuleProblem.ExternalIdentifier.Required")
            .MaximumLength(100).WithMessage("ModuleProblem.ExternalIdentifier.TooLong");

        RuleFor(p => p.Order)
            .GreaterThanOrEqualTo(1).WithMessage("ModuleProblem.Order.Invalid");

        RuleFor(p => p.Kind)
            .IsInEnum().WithMessage("ModuleProblem.Kind.Invalid");

        RuleFor(p => p.GitHubTaskId)
            .Null().WithMessage("ModuleProblem.GitHubTaskId.NotAllowed")
            .When(p => p.Kind == ProblemKind.CodeforcesProblem);

        RuleFor(p => p.GitHubTaskId)
            .Must(id => id.HasValue && id.Value != Guid.Empty)
            .WithMessage("ModuleProblem.GitHubTaskId.Required")
            .When(p => p.Kind == ProblemKind.GitHubTask);
    }
}
