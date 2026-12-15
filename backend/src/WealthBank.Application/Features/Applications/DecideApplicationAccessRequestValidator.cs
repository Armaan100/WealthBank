using FluentValidation;

namespace WealthBank.Application.Features.Applications;

public sealed class DecideApplicationAccessRequestValidator : AbstractValidator<DecideApplicationAccessRequest>
{
    public DecideApplicationAccessRequestValidator()
    {
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}
