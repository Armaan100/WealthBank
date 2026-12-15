using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Profile;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Profiles;

public sealed class ProfileService(
    UserManager<ApplicationUser> userManager,
    AppDbContext dbContext,
    IGovIdProtector govIdProtector,
    IKycService kycService,
    INotificationService notificationService,
    IClock clock,
    ILogger<ProfileService> logger) : IProfileService
{
    public async Task<ProfileResult> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await GetUserOrThrowAsync(userId);
        var profile = await GetOwnProfileOrThrowAsync(userId, cancellationToken);

        return new ProfileResult(
            UserId: userId,
            FullName: profile.FullName,
            MobileNumber: profile.MobileNumber,
            Email: user.Email!,
            EmailConfirmed: user.EmailConfirmed,
            DateOfBirth: profile.DateOfBirth,
            Gender: profile.Gender?.ToString(),
            Nationality: profile.Nationality,
            CurrentAddress: ToDto(profile.CurrentAddress),
            PermanentAddress: ToDto(profile.PermanentAddress),
            AddressSameAsCurrent: profile.AddressSameAsCurrent,
            EmploymentType: profile.Employment?.ToString(),
            EmployerName: profile.EmployerName,
            AnnualIncome: profile.AnnualIncome,
            GovId: profile.GovIdCiphertext is null ? null : govIdProtector.Unprotect(profile.GovIdCiphertext),
            GovIdMasked: profile.GovIdMasked,
            CompletionPercentage: profile.CompletionPercentage,
            IsComplete: profile.IsComplete,
            AddressReverificationRequired: profile.AddressReverificationRequired);
    }

    public async Task<UpdateProfileOutcome> UpdateProfileAsync(
        Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var profile = await GetOwnProfileOrThrowAsync(userId, cancellationToken);
        var now = clock.UtcNow;

        if (!string.IsNullOrWhiteSpace(request.GovId))
        {
            var protectedGovId = govIdProtector.Protect(request.GovId);

            // PROF-08: the same gov ID must not already belong to a
            // DIFFERENT customer. Deliberately generic failure message and a
            // logged warning (not the raw ID) rather than an exception - this
            // is an expected, everyday adversarial input, not a bug.
            var alreadyUsedByAnotherCustomer = await dbContext.CustomerProfiles
                .AnyAsync(p => p.GovIdHash == protectedGovId.Hash && p.UserId != userId, cancellationToken);
            if (alreadyUsedByAnotherCustomer)
            {
                logger.LogWarning(
                    "Rejected profile update for user {UserId}: submitted government ID already registered to another account. Flagged for fraud review.",
                    userId);
                return UpdateProfileOutcome.Failure("This ID is already registered. Contact support.");
            }

            profile.UpdateGovId(protectedGovId.Ciphertext, protectedGovId.Hash, protectedGovId.Masked, now);
        }

        profile.UpdatePersonalDetails(
            request.FullName,
            request.MobileNumber,
            request.DateOfBirth,
            Enum.Parse<Gender>(request.Gender, ignoreCase: true),
            request.Nationality,
            now);

        var previousCurrentAddress = profile.CurrentAddress;
        var newCurrentAddress = ToDomain(request.CurrentAddress);

        profile.UpdateAddress(
            newCurrentAddress,
            request.AddressSameAsCurrent ? null : ToDomain(request.PermanentAddress!),
            request.AddressSameAsCurrent,
            now);

        // KYC-08: a VERIFIED customer who changes their current address
        // needs the address proof re-checked. Checked here (not in
        // KycService) because this is the one place that knows the address
        // actually changed, not just was resubmitted unchanged.
        if (previousCurrentAddress is not null && previousCurrentAddress != newCurrentAddress)
        {
            var kycStatus = await kycService.GetStatusAsync(userId, cancellationToken);
            if (kycStatus.OverallStatus == KycOverallStatus.Verified)
            {
                profile.FlagAddressReverificationRequired(now);
                await notificationService.NotifyKycReverificationRequiredAsync(userId, cancellationToken);
            }
        }

        profile.UpdateEmployment(
            Enum.Parse<EmploymentType>(request.EmploymentType, ignoreCase: true),
            request.EmployerName,
            request.AnnualIncome,
            now);

        await dbContext.SaveChangesAsync(cancellationToken);
        return UpdateProfileOutcome.Success;
    }

    public async Task<OnboardingStatus> GetOnboardingStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await GetUserOrThrowAsync(userId);
        var profile = await GetOwnProfileOrThrowAsync(userId, cancellationToken);

        var kycStatus = await kycService.GetStatusAsync(userId, cancellationToken);

        // Applications (APP-xx) doesn't exist yet, so that step is still
        // permanently "not started" - not a guess at its future shape, just
        // an honest reflection of what this app can check today.
        var steps = new List<OnboardingStep>
        {
            new("verify-email", "Verify email", user.EmailConfirmed, false),
            new("complete-profile", "Complete profile", profile.IsComplete, false),
            // KYC-04: an application only needs KYC at >= Submitted, not
            // fully Verified - matches "a new customer can apply right
            // away and does not have to wait for KYC approval".
            new("submit-kyc", "Submit KYC", kycStatus.OverallStatus is not KycOverallStatus.NotStarted, false),
            new("apply", "Apply for a product", false, false),
        };

        var currentIndex = steps.FindIndex(s => !s.Completed);
        if (currentIndex < 0)
        {
            currentIndex = steps.Count - 1;
        }

        steps[currentIndex] = steps[currentIndex] with { IsCurrent = true };

        var nextAction = currentIndex switch
        {
            0 => "Check your inbox and verify your email address.",
            1 => "Finish filling in your profile.",
            2 => "Submit your KYC documents.",
            _ => "Apply for a product.",
        };

        return new OnboardingStatus(steps, nextAction);
    }

    private async Task<ApplicationUser> GetUserOrThrowAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"No Identity user found for {userId} - this is only ever called with the current authenticated user's own id.");

    private async Task<CustomerProfile> GetOwnProfileOrThrowAsync(Guid userId, CancellationToken cancellationToken) =>
        await dbContext.CustomerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new InvalidOperationException($"No CustomerProfile found for user {userId} - every Identity user gets one at registration.");

    private static AddressDto? ToDto(Address? address) =>
        address is null ? null : new AddressDto(address.Street, address.City, address.State, address.PostalCode, address.Country);

    private static Address ToDomain(AddressDto dto) =>
        new(dto.Street, dto.City, dto.State, dto.PostalCode, dto.Country);
}
