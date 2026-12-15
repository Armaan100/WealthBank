namespace WealthBank.Domain.Entities;

public enum KycAccessRequestStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// An Officer's request to be assigned to one specific customer's open-pool
/// KYC case - the "pull" half of KYC assignment (the "push" half is an
/// Admin/SubAdmin directly assigning a case via
/// CustomerProfile.AssignKycOfficer). Always routed to whichever Admin or
/// SubAdmin created the requesting Officer (StaffProfile.CreatedByAdminUserId) -
/// never to the whole admin pool - and scoped to this one case only: a
/// granted request does not give the Officer any standing ability to pick up
/// other cases themself.
/// </summary>
public sealed class KycAccessRequest
{
    public Guid Id { get; private set; }

    public Guid CustomerUserId { get; private set; }

    public Guid RequestedByOfficerUserId { get; private set; }

    public Guid RoutedToAdminUserId { get; private set; }

    public KycAccessRequestStatus Status { get; private set; }

    public DateTime RequestedAtUtc { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecisionNote { get; private set; }

    private KycAccessRequest()
    {
    }

    private KycAccessRequest(Guid id, Guid customerUserId, Guid requestedByOfficerUserId, Guid routedToAdminUserId, DateTime nowUtc)
    {
        Id = id;
        CustomerUserId = customerUserId;
        RequestedByOfficerUserId = requestedByOfficerUserId;
        RoutedToAdminUserId = routedToAdminUserId;
        Status = KycAccessRequestStatus.Pending;
        RequestedAtUtc = nowUtc;
    }

    public static KycAccessRequest Create(Guid customerUserId, Guid requestedByOfficerUserId, Guid routedToAdminUserId, DateTime nowUtc) =>
        new(Guid.NewGuid(), customerUserId, requestedByOfficerUserId, routedToAdminUserId, nowUtc);

    public void Approve(Guid deciderUserId, DateTime nowUtc)
    {
        if (Status != KycAccessRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        Status = KycAccessRequestStatus.Approved;
        DecidedByUserId = deciderUserId;
        DecidedAtUtc = nowUtc;
    }

    public void Reject(Guid deciderUserId, string? note, DateTime nowUtc)
    {
        if (Status != KycAccessRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        Status = KycAccessRequestStatus.Rejected;
        DecidedByUserId = deciderUserId;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }
}
