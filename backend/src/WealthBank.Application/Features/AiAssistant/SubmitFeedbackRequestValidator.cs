using FluentValidation;

namespace WealthBank.Application.Features.AiAssistant;

public sealed class SubmitFeedbackRequestValidator : AbstractValidator<SubmitFeedbackRequest>
{
    public SubmitFeedbackRequestValidator()
    {
        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}
