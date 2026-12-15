using WealthBank.Application.Features.Profile;

namespace WealthBank.Application.Abstractions;

/// <summary>PROF-01..06, PROF-08.</summary>
public interface IProfileService
{
    Task<ProfileResult> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<UpdateProfileOutcome> UpdateProfileAsync(
        Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken);

    /// <summary>PROF-06.</summary>
    Task<OnboardingStatus> GetOnboardingStatusAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record ProfileResult(
    Guid UserId,
    string FullName,
    string MobileNumber,
    string Email,
    bool EmailConfirmed,
    DateOnly? DateOfBirth,
    string? Gender,
    string? Nationality,
    AddressDto? CurrentAddress,
    AddressDto? PermanentAddress,
    bool AddressSameAsCurrent,
    string? EmploymentType,
    string? EmployerName,
    decimal? AnnualIncome,
    // Decrypted - safe here ONLY because this result is always for the
    // profile's own owner (PROF-04: "...except to the owner on the edit
    // screen"). Any future screen showing someone ELSE's profile must use
    // GovIdMasked instead, never this.
    string? GovId,
    string? GovIdMasked,
    int CompletionPercentage,
    bool IsComplete,
    bool AddressReverificationRequired);

public sealed record UpdateProfileOutcome(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static readonly UpdateProfileOutcome Success = new(true, []);

    public static UpdateProfileOutcome Failure(IReadOnlyList<string> errors) => new(false, errors);

    public static UpdateProfileOutcome Failure(string error) => new(false, [error]);
}

public sealed record OnboardingStep(string Key, string Label, bool Completed, bool IsCurrent);

public sealed record OnboardingStatus(IReadOnlyList<OnboardingStep> Steps, string NextAction);
