using FluentValidation;

namespace WealthBank.Application.Features.Auth;

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.NewPassword).MustMeetPasswordPolicy(); // AUTH-02, same policy as registration
    }
}
