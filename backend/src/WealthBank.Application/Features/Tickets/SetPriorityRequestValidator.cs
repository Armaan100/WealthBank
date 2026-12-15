using FluentValidation;
using WealthBank.Domain.Entities;

namespace WealthBank.Application.Features.Tickets;

public sealed class SetPriorityRequestValidator : AbstractValidator<SetPriorityRequest>
{
    public SetPriorityRequestValidator()
    {
        RuleFor(x => x.Priority)
            .NotEmpty()
            .Must(p => Enum.TryParse<TicketPriority>(p, ignoreCase: true, out _))
            .WithMessage("Priority must be one of: Low, Medium, High, Urgent.");
    }
}
