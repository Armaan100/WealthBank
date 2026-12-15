using FluentValidation;
using WealthBank.Domain.Entities;

namespace WealthBank.Application.Features.Kyc;

public sealed class RejectDocumentRequestValidator : AbstractValidator<RejectDocumentRequest>
{
    public RejectDocumentRequestValidator()
    {
        RuleFor(x => x.ReasonCode)
            .NotEmpty()
            .Must(code => Enum.TryParse<DocumentRejectionReasonCode>(code, ignoreCase: true, out _))
            .WithMessage("Invalid rejection reason code.");

        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}
