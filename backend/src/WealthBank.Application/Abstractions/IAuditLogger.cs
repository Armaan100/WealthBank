namespace WealthBank.Application.Abstractions;

/// <summary>
/// ADM-03: "who did what, when, from which IP." A thin seam so every
/// feature service can log without knowing HOW the actor/IP are resolved -
/// Infrastructure's implementation reads them from the current HTTP
/// request (IHttpContextAccessor), so no calling method's signature needs
/// to carry an IP address parameter just to support this.
/// </summary>
public interface IAuditLogger
{
    Task LogAsync(Guid? actorUserId, string? actorEmail, string action, string? details, CancellationToken cancellationToken);
}

/// <summary>The fixed set of audit action codes (ADM-03 names: logins, status changes, document access, role changes).</summary>
public static class AuditActions
{
    public const string LoginSuccess = "Login.Success";
    public const string LoginFailure = "Login.Failure";
    public const string KycDocumentVerified = "Kyc.DocumentVerified";
    public const string KycDocumentRejected = "Kyc.DocumentRejected";
    public const string KycAssigned = "Kyc.Assigned";
    public const string KycAccessRequested = "Kyc.AccessRequested";
    public const string KycAccessApproved = "Kyc.AccessApproved";
    public const string KycAccessRejected = "Kyc.AccessRejected";
    public const string ApplicationStatusChanged = "Application.StatusChanged";
    public const string ApplicationAssigned = "Application.Assigned";
    public const string ApplicationAccessRequested = "Application.AccessRequested";
    public const string ApplicationAccessApproved = "Application.AccessApproved";
    public const string ApplicationAccessRejected = "Application.AccessRejected";
    public const string DocumentAccessed = "Document.Accessed";
    public const string StaffCreated = "Staff.Created";
    public const string StaffDeactivated = "Staff.Deactivated";
    public const string StaffReactivated = "Staff.Reactivated";
    public const string PasswordChanged = "Password.Changed";
}


