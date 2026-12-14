using FluentValidation;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Validators;

public class AdminCreateUserRequestValidator : AbstractValidator<AdminCreateUserRequest>
{
    public AdminCreateUserRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n))
            .WithMessage("Name is required.")
            .MaximumLength(100)
            .WithMessage("Name must not exceed 100 characters.");

        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage("Email is required.")
            .EmailAddress()
            .WithMessage("Email must be a valid email address.")
            .MaximumLength(256)
            .WithMessage("Email must not exceed 256 characters.");

        RuleFor(x => x.Password)
            .Must(p => !string.IsNullOrWhiteSpace(p))
            .WithMessage("Password is required.")
            .MinimumLength(8)
            .WithMessage("Password must be at least 8 characters long.")
            .MaximumLength(128)
            .WithMessage("Password must not exceed 128 characters.")
            .Matches(@"[a-zA-Z]")
            .WithMessage("Password must contain at least one letter.")
            .Matches(@"[0-9]")
            .WithMessage("Password must contain at least one digit.");

        RuleFor(x => x.Role)
            .Must(r => Enum.IsDefined((UserRole)r))
            .WithMessage("Role must be a valid user role.");
    }
}
