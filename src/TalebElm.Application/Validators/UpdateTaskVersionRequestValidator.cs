using FluentValidation;
using TalebElm.Application.DTOs;

namespace TalebElm.Application.Validators;

public class UpdateTaskVersionRequestValidator : AbstractValidator<UpdateTaskVersionRequest>
{
    private const string GitShaPattern = "^[0-9a-fA-F]{40}$";

    public UpdateTaskVersionRequestValidator()
    {
        RuleFor(request => request.VersionTag)
            .NotEmpty().WithMessage("VersionTag is required.")
            .Must(value => !string.IsNullOrWhiteSpace(value)).WithMessage("VersionTag must not be blank.")
            .MaximumLength(50).WithMessage("VersionTag must not exceed 50 characters.");

        RuleFor(request => request.CommitSha)
            .NotEmpty().WithMessage("CommitSha is required.")
            .Matches(GitShaPattern).WithMessage("CommitSha must be a 40-character hexadecimal Git SHA.");

        RuleFor(request => request.WorkflowFileSha)
            .NotEmpty().WithMessage("WorkflowFileSha is required.")
            .Matches(GitShaPattern).WithMessage("WorkflowFileSha must be a 40-character hexadecimal Git SHA.");

        RuleFor(request => request.TestTreeSha)
            .NotEmpty().WithMessage("TestTreeSha is required.")
            .Matches(GitShaPattern).WithMessage("TestTreeSha must be a 40-character hexadecimal Git SHA.");

        RuleFor(request => request.Status)
            .IsInEnum().WithMessage("Status must be a valid TaskVersionStatus value.");
    }
}
