using FluentValidation;

namespace WealthBank.Application.Features.Applications;

public sealed class RequestDocumentsRequestValidator : AbstractValidator<RequestDocumentsRequest>
{
    public RequestDocumentsRequestValidator()
    {
        RuleFor(x => x.Comment).NotEmpty().MaximumLength(1000);
    }
}
