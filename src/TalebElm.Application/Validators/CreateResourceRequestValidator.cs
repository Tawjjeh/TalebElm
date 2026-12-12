using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Validators;

public class CreateResourceRequestValidator : AbstractValidator<CreateResourceRequest>
{
    public CreateResourceRequestValidator()
    {
        RuleFor(x => x.Title)
            .Must(t => !string.IsNullOrWhiteSpace(t))
            .WithMessage("Title is required.")
            .MaximumLength(200)
            .WithMessage("Title must not exceed 200 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(1000)
            .WithMessage("Description must not exceed 1000 characters.")
            .When(x => x.Description is not null);

        RuleFor(x => x.Kind)
            .Must(k => Enum.IsDefined((ResourceKind)k))
            .WithMessage("Kind must be a valid resource kind.");

        RuleFor(x => x.Url)
            .MaximumLength(2000)
            .WithMessage("Url must not exceed 2000 characters.")
            .Must(ResourceHubValidationRules.BeValidHttpUrl)
            .WithMessage("Url must be an absolute http or https URL.")
            .When(x => !string.IsNullOrWhiteSpace(x.Url));

        RuleFor(x => x.Citation)
            .MaximumLength(500)
            .WithMessage("Citation must not exceed 500 characters.")
            .When(x => x.Citation is not null);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Url) || !string.IsNullOrWhiteSpace(x.Citation))
            .WithMessage("Either Url or Citation must be provided.");

        RuleFor(x => x.Language)
            .Must(l => !string.IsNullOrWhiteSpace(l))
            .WithMessage("Language is required.")
            .MaximumLength(10)
            .WithMessage("Language must not exceed 10 characters.");

        RuleFor(x => x.Level)
            .Must(l => Enum.IsDefined((ResourceLevel)l))
            .WithMessage("Level must be a valid resource level.");
    }
}
