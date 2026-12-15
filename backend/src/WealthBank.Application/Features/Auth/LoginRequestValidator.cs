using FluentValidation;

namespace WealthBank.Application.Features.Auth;

/// <summary>
/// Deliberately shallow - just "these fields were sent" (shape validation).
/// NOT the password policy check from RegisterCustomerRequestValidator:
/// re-checking "does this password look strong" during LOGIN would let an
/// attacker learn the password policy's exact rules from a login endpoint,
/// and more importantly it's irrelevant here - we're checking a hash match,
/// not re-validating a new password.
/// </summary>
public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}
