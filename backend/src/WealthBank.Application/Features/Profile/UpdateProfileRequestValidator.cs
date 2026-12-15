using FluentValidation;
using WealthBank.Domain.Entities;

namespace WealthBank.Application.Features.Profile;

/// <summary>Server-side enforcement of PROF-01..04. The frontend mirrors this with Zod for instant feedback; this copy is the one that actually matters.</summary>
public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);

        RuleFor(x => x.MobileNumber)
            .NotEmpty()
            .Matches(@"^\+?[0-9]{10,15}$")
            .WithMessage("Mobile number must be 10-15 digits, optionally starting with '+'.");

        // PROF-01: a real date of birth, for a customer old enough to open
        // an account - not just "not empty". 120 catches fat-finger typos
        // (e.g. a birth year of 1900 instead of 2000) without hardcoding any
        // one country's exact legal age for every product.
        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob <= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Date of birth cannot be in the future.")
            .Must(dob => Age(dob) >= 18)
            .WithMessage("You must be at least 18 years old.")
            .Must(dob => Age(dob) <= 120)
            .WithMessage("Please check the date of birth.");

        RuleFor(x => x.Gender)
            .NotEmpty()
            .Must(g => Enum.TryParse<Gender>(g, ignoreCase: true, out _))
            .WithMessage("Gender must be one of: Male, Female, Other, PreferNotToSay.");

        RuleFor(x => x.Nationality).NotEmpty().MaximumLength(100);

        RuleFor(x => x.CurrentAddress).NotNull().SetValidator(new AddressDtoValidator());

        // PermanentAddress is only required when it's NOT a copy of CurrentAddress.
        RuleFor(x => x.PermanentAddress)
            .NotNull()
            .WithMessage("Permanent address is required (or mark it as 'same as current address').")
            .SetValidator(new AddressDtoValidator()!)
            .When(x => !x.AddressSameAsCurrent);

        RuleFor(x => x.EmploymentType)
            .NotEmpty()
            .Must(e => Enum.TryParse<EmploymentType>(e, ignoreCase: true, out _))
            .WithMessage("Employment type must be one of: Salaried, SelfEmployed, Student, Retired, Unemployed.");

        RuleFor(x => x.EmployerName)
            .NotEmpty()
            .WithMessage("Employer name is required for salaried/self-employed customers.")
            .When(x => IsEmployed(x.EmploymentType));

        RuleFor(x => x.AnnualIncome).GreaterThanOrEqualTo(0);

        // GovId is optional here only in the sense of "may be left unchanged" -
        // ProfileService rejects an update that would leave it unset entirely
        // (PROF-04 is Must-have). When it IS supplied, this is the shape check:
        // a real Indian PAN - 5 letters, 4 digits, 1 letter (e.g. ABCDE1234F).
        RuleFor(x => x.GovId)
            .Matches(@"^[A-Za-z]{5}[0-9]{4}[A-Za-z]{1}$")
            .WithMessage("Enter a valid PAN (5 letters, 4 digits, 1 letter - e.g. ABCDE1234F).")
            .When(x => !string.IsNullOrWhiteSpace(x.GovId));
    }

    private static bool IsEmployed(string employmentType) =>
        Enum.TryParse<EmploymentType>(employmentType, ignoreCase: true, out var parsed)
        && parsed is EmploymentType.Salaried or EmploymentType.SelfEmployed;

    private static int Age(DateOnly dateOfBirth)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - dateOfBirth.Year;
        if (today < dateOfBirth.AddYears(age))
        {
            age--;
        }

        return age;
    }
}
