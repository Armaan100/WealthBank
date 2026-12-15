using FluentValidation;

namespace WealthBank.Application.Features.Applications;

public sealed class AssignApplicationRequestValidator : AbstractValidator<AssignApplicationRequest>
{
    public AssignApplicationRequestValidator()
    {
        RuleFor(x => x.AssigneeUserId).NotEmpty();
    }
}
