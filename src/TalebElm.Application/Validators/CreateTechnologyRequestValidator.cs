using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Validators;

public class CreateTechnologyRequestValidator : AbstractValidator<CreateTechnologyRequest>
{
    public CreateTechnologyRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n))
            .WithMessage("Name is required.")
            .MaximumLength(100)
            .WithMessage("Name must not exceed 100 characters.");

        RuleFor(x => x.Slug)
            .Must(s => !string.IsNullOrWhiteSpace(s))
            .WithMessage("Slug is required.")
            .MaximumLength(100)
            .WithMessage("Slug must not exceed 100 characters.")
            .Must(ResourceHubValidationRules.BeValidSlug)
            .WithMessage("Slug must contain only letters, digits, and single hyphens.");

        RuleFor(x => x.Description)
            .MaximumLength(500)
            .WithMessage("Description must not exceed 500 characters.")
            .When(x => x.Description is not null);

        RuleFor(x => x.Kind)
            .Must(k => Enum.IsDefined((TechnologyKind)k))
            .WithMessage("Kind must be a valid technology kind.");

        RuleFor(x => x.Order)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Order must be at least 1.");
    }
}
