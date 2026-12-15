namespace WealthBank.Application.Abstractions;

/// <summary>
/// The fixed set of roles in the system (see docs/01-business-requirements.md,
/// actors & roles). A plain static class of string constants, not an enum -
/// ASP.NET Identity's role system is string-based (RoleManager, [Authorize(Roles = "...")]),
/// so this just gives those strings one typo-proof place to come from
/// instead of being retyped at every call site.
/// </summary>
public static class RoleNames
{
    public const string Customer = "Customer";
    public const string Officer = "Officer";
    public const string Agent = "Agent";

    /// <summary>The single seeded super-admin. Sees and manages everything; the only role that can create a SubAdmin.</summary>
    public const string Admin = "Admin";

    /// <summary>Created only by Admin. Can create Officer/Agent staff and manage (deactivate/reactivate) only the staff it created.</summary>
    public const string SubAdmin = "SubAdmin";

    public static readonly string[] All = [Customer, Officer, Agent, Admin, SubAdmin];
}
