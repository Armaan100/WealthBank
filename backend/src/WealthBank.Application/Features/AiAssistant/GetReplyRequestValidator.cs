using FluentValidation;
using WealthBank.Application.Abstractions;

namespace WealthBank.Application.Features.AiAssistant;

public sealed class GetReplyRequestValidator : AbstractValidator<GetReplyRequest>
{
    public GetReplyRequestValidator()
    {
        RuleFor(x => x.Tone)
            .NotEmpty()
            .Must(t => Enum.TryParse<ReplyTone>(t, ignoreCase: true, out _))
            .WithMessage("Tone must be one of: Empathetic, Concise, Formal.");
    }
}
