using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Email;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Admin;

public sealed class AdminService(
    UserManager<ApplicationUser> userManager,
    AppDbContext dbContext,
    IEmailQueue emailQueue,
    IAuditLogger auditLogger,
    IClock clock,
    IOptions<FrontendOptions> frontendOptions) : IAdminService
{
    // Every staff-tier role, used when the Main Admin lists/manages everyone.
    private static readonly string[] AllStaffRoles = [RoleNames.Officer, RoleNames.Agent, RoleNames.Admin, RoleNames.SubAdmin];

    // What each creator is allowed to create. Main Admin can mint a SubAdmin;
    // a SubAdmin can only mint front-line staff, never another admin tier.
    private static readonly string[] MainAdminCreatableRoles = [RoleNames.SubAdmin, RoleNames.Officer, RoleNames.Agent];
    private static readonly string[] SubAdminCreatableRoles = [RoleNames.Officer, RoleNames.Agent];

    public async Task<StaffActionOutcome> CreateStaffUserAsync(
        Guid actorAdminUserId, bool isMainAdmin, string fullName, string email, string role, CancellationToken cancellationToken)
    {
        var allowedRoles = isMainAdmin ? MainAdminCreatableRoles : SubAdminCreatableRoles;
        if (!allowedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
        {
            return StaffActionOutcome.Failure(
                isMainAdmin ? "Role must be SubAdmin, Officer or Agent." : "Role must be Officer or Agent.", 400);
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            return StaffActionOutcome.Failure("An account with this email already exists.", 409);
        }

        var temporaryPassword = GenerateTemporaryPassword();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            EmailConfirmed = true, // staff don't go through AUTH-03's verify-email flow - an Admin vouches for them instead.
            MustChangePassword = true, // AUTH-09.
        };

        var createResult = await userManager.CreateAsync(user, temporaryPassword);
        if (!createResult.Succeeded)
        {
            return StaffActionOutcome.Failure(string.Join(" ", createResult.Errors.Select(e => e.Description)), 400);
        }

        await userManager.AddToRoleAsync(user, role);

        var now = clock.UtcNow;
        dbContext.StaffProfiles.Add(StaffProfile.Create(user.Id, fullName, actorAdminUserId, now));
        await dbContext.SaveChangesAsync(cancellationToken);

        emailQueue.Enqueue(new QueuedEmail(
            email,
            "Your WealthBank staff account has been created",
            EmailTemplate.Build(
                "Your staff account is ready",
                $"""
                <p style="margin: 0 0 12px;">An account has been created for you on WealthBank, with the {WebUtility.HtmlEncode(role)} role.</p>
                <p style="margin: 0 0 12px;">Temporary password: <strong>{WebUtility.HtmlEncode(temporaryPassword)}</strong></p>
                <p style="margin: 0;">You'll be asked to choose a new password the first time you log in.</p>
                """,
                ("Log in to WealthBank", $"{frontendOptions.Value.BaseUrl}/login"))));

        await auditLogger.LogAsync(actorAdminUserId, null, AuditActions.StaffCreated, $"{email} ({role})", cancellationToken);

        return StaffActionOutcome.Success(user.Id);
    }

    public async Task<IReadOnlyList<StaffUserSummary>> GetStaffUsersAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken)
    {
        var results = new List<StaffUserSummary>();
        foreach (var role in AllStaffRoles)
        {
            var usersInRole = await userManager.GetUsersInRoleAsync(role);
            foreach (var user in usersInRole)
            {
                var profile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == user.Id, cancellationToken);

                // A SubAdmin only ever sees staff it personally created - never
                // the Main Admin, never another SubAdmin, never another
                // SubAdmin's officers/agents.
                if (!isMainAdmin && profile?.CreatedByAdminUserId != callerUserId)
                {
                    continue;
                }

                results.Add(new StaffUserSummary(
                    user.Id,
                    profile?.FullName ?? user.Email!,
                    user.Email!,
                    role,
                    await userManager.IsLockedOutAsync(user),
                    profile?.CreatedAtUtc ?? DateTime.UnixEpoch));
            }
        }

        return results.OrderByDescending(u => u.CreatedAtUtc).ToList();
    }

    public async Task<StaffActionOutcome> DeactivateStaffUserAsync(Guid actorAdminUserId, bool isMainAdmin, Guid userId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return StaffActionOutcome.Failure("Staff user not found.", 404);
        }

        var ownershipError = await CheckOwnsStaffAsync(actorAdminUserId, isMainAdmin, userId, cancellationToken);
        if (ownershipError is not null)
        {
            return ownershipError;
        }

        // Far-future lockout, not a delete - the account and its whole
        // history (every action it ever took) stay intact for audit.
        await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await auditLogger.LogAsync(actorAdminUserId, null, AuditActions.StaffDeactivated, user.Email, cancellationToken);

        return StaffActionOutcome.Success();
    }

    public async Task<StaffActionOutcome> ReactivateStaffUserAsync(Guid actorAdminUserId, bool isMainAdmin, Guid userId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return StaffActionOutcome.Failure("Staff user not found.", 404);
        }

        var ownershipError = await CheckOwnsStaffAsync(actorAdminUserId, isMainAdmin, userId, cancellationToken);
        if (ownershipError is not null)
        {
            return ownershipError;
        }

        await userManager.SetLockoutEndDateAsync(user, null);
        await auditLogger.LogAsync(actorAdminUserId, null, AuditActions.StaffReactivated, user.Email, cancellationToken);

        return StaffActionOutcome.Success();
    }

    public async Task<DashboardMetrics> GetDashboardMetricsAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken)
    {
        var applicationsQuery = dbContext.Applications.AsQueryable();
        var ticketsQuery = dbContext.Tickets.AsQueryable();

        if (!isMainAdmin)
        {
            // A SubAdmin's dashboard reflects only applications/tickets handled
            // by officers/agents THEY created - not the whole bank's activity.
            var ownStaffIds = await GetStaffIdsCreatedByAsync(callerUserId, cancellationToken);
            applicationsQuery = applicationsQuery.Where(a => a.AssignedOfficerUserId != null && ownStaffIds.Contains(a.AssignedOfficerUserId.Value));
            ticketsQuery = ticketsQuery.Where(t => t.AssignedAgentUserId != null && ownStaffIds.Contains(t.AssignedAgentUserId.Value));
        }

        var applications = await applicationsQuery.ToListAsync(cancellationToken);
        var products = await dbContext.Products.ToDictionaryAsync(p => p.Code, cancellationToken);

        var byStatus = applications
            .GroupBy(a => a.Status)
            .Select(g => new ApplicationsByStatusEntry(g.Key, g.Count()))
            .OrderBy(e => e.Status)
            .ToList();

        var byProduct = applications
            .GroupBy(a => a.ProductCode)
            .Select(g => new ApplicationsByProductEntry(
                g.Key, products.TryGetValue(g.Key, out var product) ? product.Name : g.Key, g.Count()))
            .OrderByDescending(e => e.Count)
            .ToList();

        // "Decision time": from submission to the first terminal decision
        // (Approved/Rejected). Withdrawn/Expired are the CUSTOMER'S choice
        // or inaction, not a decision an officer made, so they're excluded.
        var decided = applications
            .Where(a => a.Status is ApplicationStatus.Approved or ApplicationStatus.Rejected && a.SubmittedAtUtc is not null)
            .Select(a => (a.UpdatedAtUtc - a.SubmittedAtUtc!.Value).TotalHours)
            .ToList();
        var averageDecisionTimeHours = decided.Count > 0 ? decided.Average() : (double?)null;

        var now = clock.UtcNow;
        var slaBreachCount = applications.Count(a =>
            a.Status is ApplicationStatus.Submitted or ApplicationStatus.UnderReview && now - a.UpdatedAtUtc > TimeSpan.FromHours(48));

        var openTicketCount = await ticketsQuery.CountAsync(t => t.Status != TicketStatus.Closed, cancellationToken);

        return new DashboardMetrics(byStatus, byProduct, averageDecisionTimeHours, slaBreachCount, openTicketCount);
    }

    public async Task<IReadOnlyList<AuditLogEntryDto>> GetAuditLogAsync(
        AuditLogFilter filter, Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken)
    {
        var query = dbContext.AuditLogEntries.AsQueryable();

        if (!isMainAdmin)
        {
            // A SubAdmin sees only its own actions plus actions taken by staff it created.
            var ownStaffIds = await GetStaffIdsCreatedByAsync(callerUserId, cancellationToken);
            var visibleActorIds = ownStaffIds.Append(callerUserId).ToList();
            query = query.Where(a => a.ActorUserId != null && visibleActorIds.Contains(a.ActorUserId.Value));
        }

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            query = query.Where(a => a.Action == filter.Action);
        }

        if (filter.ActorUserId is not null)
        {
            query = query.Where(a => a.ActorUserId == filter.ActorUserId);
        }

        if (filter.FromUtc is not null)
        {
            query = query.Where(a => a.CreatedAtUtc >= filter.FromUtc);
        }

        if (filter.ToUtc is not null)
        {
            query = query.Where(a => a.CreatedAtUtc <= filter.ToUtc);
        }

        var entries = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);

        // Some call sites (KYC verify/reject, application pickup/approve/reject,
        // document access) log the actor's id but never resolved their email at
        // the time, leaving ActorEmail null - the Admin UI showed a blank "-"
        // Actor for every one of those rows even though ActorUserId was there
        // all along. Backfilling it here (one query, read-side) fixes every
        // existing row too, not just future log calls.
        var missingEmailIds = entries
            .Where(a => a.ActorEmail is null && a.ActorUserId is not null)
            .Select(a => a.ActorUserId!.Value)
            .Distinct()
            .ToList();

        var emailById = missingEmailIds.Count == 0
            ? []
            : await userManager.Users
                .Where(u => missingEmailIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Email!, cancellationToken);

        return entries
            .Select(a => new AuditLogEntryDto(
                a.Id,
                a.ActorUserId,
                a.ActorEmail ?? (a.ActorUserId is not null && emailById.TryGetValue(a.ActorUserId.Value, out var email) ? email : null),
                a.Action,
                a.Details,
                a.IpAddress,
                a.CreatedAtUtc))
            .ToList();
    }

    /// <summary>Null means "allowed"; otherwise the 403/404 to return. A SubAdmin may only act on staff where CreatedByAdminUserId is itself.</summary>
    private async Task<StaffActionOutcome?> CheckOwnsStaffAsync(Guid actorAdminUserId, bool isMainAdmin, Guid targetUserId, CancellationToken cancellationToken)
    {
        if (isMainAdmin)
        {
            return null;
        }

        var profile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == targetUserId, cancellationToken);
        return profile?.CreatedByAdminUserId == actorAdminUserId
            ? null
            : StaffActionOutcome.Failure("You can only manage staff accounts you created.", 403);
    }

    private async Task<List<Guid>> GetStaffIdsCreatedByAsync(Guid callerUserId, CancellationToken cancellationToken) =>
        await dbContext.StaffProfiles
            .Where(p => p.CreatedByAdminUserId == callerUserId)
            .Select(p => p.UserId)
            .ToListAsync(cancellationToken);

    /// <summary>Guaranteed to satisfy AUTH-02's policy (min 8, upper, lower, digit, symbol) by construction, then shuffled so the fixed character classes aren't always in the same position.</summary>
    private static string GenerateTemporaryPassword()
    {
        const string uppers = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lowers = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "!@#$%^&*";

        var chars = new List<char>
        {
            uppers[RandomNumberGenerator.GetInt32(uppers.Length)],
            lowers[RandomNumberGenerator.GetInt32(lowers.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)],
        };

        const string all = uppers + lowers + digits + symbols;
        for (var i = 0; i < 8; i++)
        {
            chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        }

        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());
    }
}
