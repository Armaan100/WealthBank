using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WealthBank.Application.Abstractions;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Customers;

public sealed class CustomerDirectoryService(
    AppDbContext dbContext, UserManager<ApplicationUser> userManager, IKycService kycService) : ICustomerDirectoryService
{
    public async Task<IReadOnlyList<CustomerSearchResult>> SearchAsync(
        Guid callerUserId, string callerRole, string? query, CancellationToken cancellationToken)
    {
        // Main Admin has no restriction - everyone else only finds customers
        // reachable through a currently live assignment: a KYC case, an
        // application, or a ticket assigned to them (or, for a SubAdmin,
        // to an Officer/Agent they created).
        HashSet<Guid>? accessibleCustomerUserIds = null;

        if (callerRole != RoleNames.Admin)
        {
            var staffUserIds = new HashSet<Guid> { callerUserId };
            if (callerRole == RoleNames.SubAdmin)
            {
                var createdStaffIds = await dbContext.StaffProfiles
                    .Where(p => p.CreatedByAdminUserId == callerUserId)
                    .Select(p => p.UserId)
                    .ToListAsync(cancellationToken);
                staffUserIds.UnionWith(createdStaffIds);
            }

            var kycCustomerIds = await dbContext.CustomerProfiles
                .Where(p => p.AssignedKycOfficerUserId != null && staffUserIds.Contains(p.AssignedKycOfficerUserId.Value))
                .Select(p => p.UserId)
                .ToListAsync(cancellationToken);

            var applicationCustomerIds = await dbContext.Applications
                .Where(a => a.AssignedOfficerUserId != null && staffUserIds.Contains(a.AssignedOfficerUserId.Value))
                .Select(a => a.CustomerUserId)
                .ToListAsync(cancellationToken);

            var ticketCustomerIds = await dbContext.Tickets
                .Where(t => t.AssignedAgentUserId != null && staffUserIds.Contains(t.AssignedAgentUserId.Value))
                .Select(t => t.CustomerUserId)
                .ToListAsync(cancellationToken);

            accessibleCustomerUserIds = kycCustomerIds
                .Concat(applicationCustomerIds)
                .Concat(ticketCustomerIds)
                .ToHashSet();
        }

        var profilesQuery = dbContext.CustomerProfiles.AsQueryable();
        if (accessibleCustomerUserIds is not null)
        {
            profilesQuery = profilesQuery.Where(p => accessibleCustomerUserIds.Contains(p.UserId));
        }

        var profiles = await profilesQuery.ToListAsync(cancellationToken);
        var profileUserIds = profiles.Select(p => p.UserId).ToList();
        var users = await userManager.Users
            .Where(u => profileUserIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        var trimmedQuery = query?.Trim();
        var results = new List<CustomerSearchResult>();
        foreach (var profile in profiles)
        {
            if (!users.TryGetValue(profile.UserId, out var user))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(trimmedQuery)
                && !profile.FullName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                && !(user.Email?.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase) ?? false)
                && !profile.UserId.ToString().Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var kycStatus = await kycService.GetStatusAsync(profile.UserId, cancellationToken);
            results.Add(new CustomerSearchResult(profile.UserId, profile.FullName, user.Email!, kycStatus.OverallStatus.ToString()));
        }

        return results.OrderBy(r => r.FullName).ToList();
    }
}
