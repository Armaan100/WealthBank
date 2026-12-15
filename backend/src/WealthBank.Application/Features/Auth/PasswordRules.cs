using FluentValidation;

namespace WealthBank.Application.Features.Auth;

/// <summary>
/// AUTH-02's password policy, as one reusable FluentValidation rule instead
/// of copy-pasted into every validator that needs it (Register today,
/// Reset Password now too - previously duplicated between just those two,
/// extracted here the moment a third copy would have been needed. Identity's
/// own UserManager enforces this same policy again at the database layer
/// (see IdentityOptions.Password in DependencyInjection.cs) - deliberate
/// defence in depth: this gives a fast, friendly 400 before any database
/// work happens; Identity's check is what actually can't be bypassed.
/// </summary>
public static class PasswordRules
{
    public static IRuleBuilderOptions<T, string> MustMeetPasswordPolicy<T>(this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches(@"[\W_]").WithMessage("Password must contain at least one symbol.");
    }
}
