using FluentValidation;
using WealthBank.Domain.Entities;

namespace WealthBank.Application.Features.Applications;

public sealed class RejectApplicationRequestValidator : AbstractValidator<RejectApplicationRequest>
{
    public RejectApplicationRequestValidator()
    {
        RuleFor(x => x.ReasonCode)
            .NotEmpty()
            .Must(code => Enum.TryParse<ApplicationRejectionReasonCode>(code, ignoreCase: true, out _))
            .WithMessage("Reason code must be one of: EligibilityNotMet, IncompleteDocumentation, FraudSuspected, DuplicateApplication, Other.");

        RuleFor(x => x.InternalNote).MaximumLength(1000);
    }
}
