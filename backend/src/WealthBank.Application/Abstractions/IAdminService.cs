using WealthBank.Domain.Entities;

namespace WealthBank.Application.Abstractions;

/// <summary>
/// ADM-01, ADM-02 (minus its AI-dependent metrics - see DashboardMetrics' doc comment), ADM-03.
/// ADM-04 (product catalog management) is Could-priority and deferred, same as every other Could item so far.
///
/// Admin/SubAdmin hierarchy (added beyond the original doc, by explicit request): there is exactly
/// one Admin (the "Main Admin", seeded once, never created through the app) who sees and manages
/// everything. Admin alone can create SubAdmin accounts. A SubAdmin can create Officer/Agent staff,
/// but every read/write below is scoped to "staff this SubAdmin personally created" - they never see
/// another SubAdmin's staff, dashboard metrics, or audit entries. isMainAdmin=true bypasses every
/// scoping check; isMainAdmin=false enforces it.
/// </summary>
public interface IAdminService
{
    /// <summary>ADM-01. Main Admin may create SubAdmin/Officer/Agent; a SubAdmin may create only Officer/Agent. Never Customer, who always self-registers.</summary>
    Task<StaffActionOutcome> CreateStaffUserAsync(Guid actorAdminUserId, bool isMainAdmin, string fullName, string email, string role, CancellationToken cancellationToken);

    Task<IReadOnlyList<StaffUserSummary>> GetStaffUsersAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken);

    /// <summary>ADM-01: "deactivate", via Identity's own lockout mechanism (LockoutEnd far in the future) - the account and its history stay intact, it just can no longer sign in. A SubAdmin may only act on staff it created.</summary>
    Task<StaffActionOutcome> DeactivateStaffUserAsync(Guid actorAdminUserId, bool isMainAdmin, Guid userId, CancellationToken cancellationToken);

    Task<StaffActionOutcome> ReactivateStaffUserAsync(Guid actorAdminUserId, bool isMainAdmin, Guid userId, CancellationToken cancellationToken);

    /// <summary>ADM-02. For a SubAdmin, every figure is restricted to applications/tickets assigned to officers/agents they created.</summary>
    Task<DashboardMetrics> GetDashboardMetricsAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken);

    /// <summary>ADM-03. For a SubAdmin, restricted to their own actions plus actions taken by staff they created.</summary>
    Task<IReadOnlyList<AuditLogEntryDto>> GetAuditLogAsync(AuditLogFilter filter, Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken);
}

public sealed record StaffActionOutcome(bool Succeeded, string? Error, int StatusCode, Guid? UserId = null)
{
    public static StaffActionOutcome Success(Guid? userId = null) => new(true, null, 200, userId);

    public static StaffActionOutcome Failure(string error, int statusCode) => new(false, error, statusCode);
}

public sealed record StaffUserSummary(Guid Id, string FullName, string Email, string Role, bool IsLockedOut, DateTime CreatedAtUtc);

public sealed record ApplicationsByStatusEntry(ApplicationStatus Status, int Count);

public sealed record ApplicationsByProductEntry(string ProductCode, string ProductName, int Count);

/// <summary>
/// ADM-02 asks for "AI suggestion acceptance rate" and ticket counts "by sentiment" too -
/// both read directly from AI-04/AI-02's data, which don't exist yet (AI-xx is deferred
/// until after deployment, same decision as everywhere else in this project). Every
/// field below is computable today without AI.
/// </summary>
public sealed record DashboardMetrics(
    IReadOnlyList<ApplicationsByStatusEntry> ApplicationsByStatus,
    IReadOnlyList<ApplicationsByProductEntry> ApplicationsByProduct,
    double? AverageDecisionTimeHours,
    int SlaBreachCount,
    int OpenTicketCount);

public sealed record AuditLogFilter(string? Action, Guid? ActorUserId, DateTime? FromUtc, DateTime? ToUtc);

public sealed record AuditLogEntryDto(
    Guid Id, Guid? ActorUserId, string? ActorEmail, string Action, string? Details, string? IpAddress, DateTime CreatedAtUtc);
