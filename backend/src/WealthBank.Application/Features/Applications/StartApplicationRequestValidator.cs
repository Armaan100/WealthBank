using FluentValidation;

namespace WealthBank.Application.Features.Applications;

public sealed class StartApplicationRequestValidator : AbstractValidator<StartApplicationRequest>
{
    public StartApplicationRequestValidator()
    {
        RuleFor(x => x.ProductCode).NotEmpty().MaximumLength(20);
    }
}
