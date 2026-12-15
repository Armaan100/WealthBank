namespace WealthBank.Domain.Entities;

/// <summary>TRK-01: one row per status change, written automatically by every ProductApplication transition - never created directly by application code.</summary>
public sealed class ApplicationStatusHistoryEntry
{
    public Guid Id { get; private set; }

    public Guid ApplicationId { get; private set; }

    /// <summary>Null for the very first entry ([*] --> Draft).</summary>
    public ApplicationStatus? FromStatus { get; private set; }

    public ApplicationStatus ToStatus { get; private set; }

    /// <summary>Null when the system made the change (e.g. the 30-day draft expiry), not a person.</summary>
    public Guid? ActorUserId { get; private set; }

    public DateTime TimestampUtc { get; private set; }

    /// <summary>TRK-01/TRK-04: safe to show the customer. Never the officer's internal note.</summary>
    public string? CustomerVisibleComment { get; private set; }

    /// <summary>Never sent to the customer (TRK-04) - officer/back-office eyes only.</summary>
    public string? InternalNote { get; private set; }

    private ApplicationStatusHistoryEntry()
    {
    }

    public ApplicationStatusHistoryEntry(
        Guid applicationId,
        ApplicationStatus? fromStatus,
        ApplicationStatus toStatus,
        Guid? actorUserId,
        DateTime timestampUtc,
        string? customerVisibleComment,
        string? internalNote)
    {
        Id = Guid.NewGuid();
        ApplicationId = applicationId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ActorUserId = actorUserId;
        TimestampUtc = timestampUtc;
        CustomerVisibleComment = customerVisibleComment;
        InternalNote = internalNote;
    }
}
