using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Validators;

public class UpdateResourceStatusRequestValidator : AbstractValidator<UpdateResourceStatusRequest>
{
    public UpdateResourceStatusRequestValidator()
    {
        RuleFor(x => x.Status)
            .Must(s => Enum.IsDefined((ResourceStatus)s))
            .WithMessage("Status must be a valid resource status.");
    }
}
