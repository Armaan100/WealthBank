namespace WealthBank.Domain.Entities;

/// <summary>
/// ADM-01's minimal counterpart to CustomerProfile - a staff account (Officer/Agent/Admin)
/// created by an Admin, not self-registered, so it needs its own tiny
/// business record for a display name. ApplicationUser deliberately holds
/// no business fields (see its own doc comment); this is that business
/// field's home for staff, the same way CustomerProfile is for customers.
/// </summary>
public sealed class StaffProfile
{
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string FullName { get; private set; }

    /// <summary>
    /// Who created this account - null only for the single seeded Admin
    /// (nobody created it through the app). A SubAdmin's staff list,
    /// dashboard and audit log are all scoped to accounts where this
    /// matches the SubAdmin's own user id.
    /// </summary>
    public Guid? CreatedByAdminUserId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private StaffProfile()
    {
        FullName = string.Empty;
    }

    private StaffProfile(Guid id, Guid userId, string fullName, Guid? createdByAdminUserId, DateTime nowUtc)
    {
        Id = id;
        UserId = userId;
        FullName = fullName;
        CreatedByAdminUserId = createdByAdminUserId;
        CreatedAtUtc = nowUtc;
    }

    public static StaffProfile Create(Guid userId, string fullName, Guid? createdByAdminUserId, DateTime nowUtc) =>
        new(Guid.NewGuid(), userId, fullName, createdByAdminUserId, nowUtc);
}
