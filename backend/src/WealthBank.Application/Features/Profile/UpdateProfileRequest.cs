namespace WealthBank.Application.Features.Profile;

/// <summary>
/// PROF-01..04. One combined request for the whole profile edit form
/// (Personal / Address / Employment / Government ID sections submitted
/// together) rather than four separate PATCH endpoints - that's the real
/// UX too: a single "Save" button on one page. GovId is nullable: leaving
/// it blank means "don't change the gov ID already on file".
/// </summary>
public sealed record UpdateProfileRequest(
    string FullName,
    string MobileNumber,
    DateOnly DateOfBirth,
    string Gender,
    string Nationality,
    AddressDto CurrentAddress,
    AddressDto? PermanentAddress,
    bool AddressSameAsCurrent,
    string EmploymentType,
    string? EmployerName,
    decimal AnnualIncome,
    string? GovId);
