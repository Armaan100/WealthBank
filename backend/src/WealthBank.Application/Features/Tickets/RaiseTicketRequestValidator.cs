using FluentValidation;
using WealthBank.Domain.Entities;

namespace WealthBank.Application.Features.Tickets;

public sealed class RaiseTicketRequestValidator : AbstractValidator<RaiseTicketRequest>
{
    public RaiseTicketRequestValidator()
    {
        RuleFor(x => x.Category)
            .NotEmpty()
            .Must(c => Enum.TryParse<TicketCategory>(c, ignoreCase: true, out _))
            .WithMessage("Category must be one of: Application, KycDocuments, Account, Technical, Complaint, Other.");

        RuleFor(x => x.Subject).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(4000);
    }
}
