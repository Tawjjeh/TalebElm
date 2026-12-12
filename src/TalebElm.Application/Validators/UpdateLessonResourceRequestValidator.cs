using FluentValidation;
using TalebElm.Application.DTOs;

namespace TalebElm.Application.Validators;

public class UpdateLessonResourceRequestValidator : AbstractValidator<UpdateLessonResourceRequest>
{
    public UpdateLessonResourceRequestValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Title is required.")
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Title must not be blank.")
            .MaximumLength(200).WithMessage("Title must not exceed 200 characters.");

        RuleFor(x => x.Kind)
            .IsInEnum().WithMessage("Kind must be a valid LessonResourceKind value.");

        RuleFor(x => x.Order)
            .GreaterThanOrEqualTo(1).WithMessage("Order must be at least 1.");

        RuleFor(x => x.Url)
            .MaximumLength(2000).WithMessage("Url must not exceed 2000 characters.")
            .Must(CreateLessonResourceRequestValidator.IsValidAbsoluteHttpUrl)
            .When(x => x.Url is not null && !string.IsNullOrWhiteSpace(x.Url))
            .WithMessage("Url must be an absolute http or https URL.");

        RuleFor(x => x.Url)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .When(x => x.Url is not null && x.Url.Length > 0)
            .WithMessage("Url must not be whitespace.");

        RuleFor(x => x.Citation)
            .MaximumLength(500).WithMessage("Citation must not exceed 500 characters.")
            .When(x => x.Citation is not null);

        RuleFor(x => x.Note)
            .MaximumLength(300).WithMessage("Note must not exceed 300 characters.")
            .When(x => x.Note is not null);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Url) || !string.IsNullOrWhiteSpace(x.Citation))
            .WithMessage("At least one of Url or Citation must be provided.");
    }
}
