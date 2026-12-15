using Microsoft.AspNetCore.Identity;

namespace WealthBank.Infrastructure.Identity;

/// <summary>
/// ASP.NET Identity's auth record: email, password hash, lockout state
/// (AccessFailedCount, LockoutEnd - exactly what AUTH-05 needs, built in,
/// no code required), email-confirmed flag (AUTH-03). Deliberately holds NO
/// business fields (full name, mobile) - those belong to Domain's
/// CustomerProfile (or StaffProfile for staff), linked by Id. This
/// separation is what keeps "how do we authenticate someone" (a framework
/// concern) separate from "who is this person, in business terms" (a
/// Domain concern).
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    /// <summary>AUTH-09: true for a staff account until its first successful password change - an auth POLICY flag, not business data, which is why it lives here rather than on StaffProfile.</summary>
    public bool MustChangePassword { get; set; }
}
