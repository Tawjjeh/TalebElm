using FluentValidation;
using TalebElm.Application.DTOs;

namespace TalebElm.Application.Validators;

public sealed class ModuleProblemRequestDTOValidator : AbstractValidator<ModuleProblemRequestDTO>
{
    private const string RepositoryNamePattern = "^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?/[A-Za-z0-9._-]{1,100}$";

    public ModuleProblemRequestDTOValidator()
    {
        RuleFor(request => request.repositoryName)
            .NotEmpty().WithMessage("repositoryName is required.")
            .Matches(RepositoryNamePattern).WithMessage("repositoryName must use the owner/repo format.")
            .Must(value => value is not null && !value.EndsWith("/.", StringComparison.Ordinal) && !value.EndsWith("/..", StringComparison.Ordinal))
            .WithMessage("Repository name cannot be '.' or '..'.");
    }
}
