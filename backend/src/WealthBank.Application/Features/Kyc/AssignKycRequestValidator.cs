using FluentValidation;

namespace WealthBank.Application.Features.Kyc;

public sealed class AssignKycRequestValidator : AbstractValidator<AssignKycRequest>
{
    public AssignKycRequestValidator()
    {
        RuleFor(x => x.AssigneeUserId).NotEmpty();
    }
}
