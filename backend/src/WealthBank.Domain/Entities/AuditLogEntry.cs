namespace WealthBank.Domain.Entities;

/// <summary>
/// ADM-03: "who did what, when, from which IP." ActorEmail is stored
/// denormalized (not just ActorUserId) so the viewer never needs a join,
/// and the record stays meaningful even if the account is later deleted.
/// ActorUserId/ActorEmail are both null for a failed login against an
/// email with no matching account - there's no "who" to record, only the
/// attempt itself.
/// </summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public string? ActorEmail { get; private set; }

    /// <summary>A short, fixed code - "Login.Success", "Application.StatusChanged", "Document.Accessed", "Staff.Created", etc. - not free text, so the viewer can filter on it.</summary>
    public string Action { get; private set; }

    public string? Details { get; private set; }

    public string? IpAddress { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private AuditLogEntry()
    {
        Action = string.Empty;
    }

    public AuditLogEntry(Guid? actorUserId, string? actorEmail, string action, string? details, string? ipAddress, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ActorUserId = actorUserId;
        ActorEmail = actorEmail;
        Action = action;
        Details = details;
        IpAddress = ipAddress;
        CreatedAtUtc = nowUtc;
    }
}
