using FluentValidation;

namespace WealthBank.Application.Features.Kyc;

public sealed class DecideKycAccessRequestValidator : AbstractValidator<DecideKycAccessRequest>
{
    public DecideKycAccessRequestValidator()
    {
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}
