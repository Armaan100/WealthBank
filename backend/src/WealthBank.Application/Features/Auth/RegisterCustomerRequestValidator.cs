using FluentValidation;

namespace WealthBank.Application.Features.Auth;

/// <summary>
/// Server-side enforcement of AUTH-01/AUTH-02. The frontend mirrors this
/// same policy with Zod for instant feedback, but the server copy is the
/// one that actually matters - client-side validation is only a UX nicety,
/// never something to trust, since a request can always skip the browser
/// entirely (curl, Postman, a malicious script).
/// </summary>
public sealed class RegisterCustomerRequestValidator : AbstractValidator<RegisterCustomerRequest>
{
    public RegisterCustomerRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256);

        RuleFor(x => x.MobileNumber)
            .NotEmpty()
            .Matches(@"^\+?[0-9]{10,15}$")
            .WithMessage("Mobile number must be 10-15 digits, optionally starting with '+'.");

        // AUTH-02 - see PasswordRules.cs for why this is shared, not duplicated.
        RuleFor(x => x.Password).MustMeetPasswordPolicy();

        // AUTH-01: consent must be explicitly given, not just omitted from the request.
        RuleFor(x => x.AcceptedTerms)
            .Equal(true)
            .WithMessage("You must accept the Terms & Privacy policy to register.");
    }
}
