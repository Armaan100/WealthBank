namespace WealthBank.Domain.Entities;

public enum ApplicationAccessRequestStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// An Officer's request to be assigned to one specific open-pool application -
/// the "pull" half of application assignment (the "push" half is an
/// Admin/SubAdmin directly assigning via ProductApplication.AssignOfficer).
/// Mirrors KycAccessRequest exactly: always routed to whichever Admin or
/// SubAdmin created the requesting Officer (StaffProfile.CreatedByAdminUserId),
/// and scoped to this one application only - a granted request gives no
/// standing ability to pick up other applications.
/// </summary>
public sealed class ApplicationAccessRequest
{
    public Guid Id { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid CustomerUserId { get; private set; }

    public Guid RequestedByOfficerUserId { get; private set; }

    public Guid RoutedToAdminUserId { get; private set; }

    public ApplicationAccessRequestStatus Status { get; private set; }

    public DateTime RequestedAtUtc { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public string? DecisionNote { get; private set; }

    private ApplicationAccessRequest()
    {
    }

    private ApplicationAccessRequest(
        Guid id, Guid applicationId, Guid customerUserId, Guid requestedByOfficerUserId, Guid routedToAdminUserId, DateTime nowUtc)
    {
        Id = id;
        ApplicationId = applicationId;
        CustomerUserId = customerUserId;
        RequestedByOfficerUserId = requestedByOfficerUserId;
        RoutedToAdminUserId = routedToAdminUserId;
        Status = ApplicationAccessRequestStatus.Pending;
        RequestedAtUtc = nowUtc;
    }

    public static ApplicationAccessRequest Create(
        Guid applicationId, Guid customerUserId, Guid requestedByOfficerUserId, Guid routedToAdminUserId, DateTime nowUtc) =>
        new(Guid.NewGuid(), applicationId, customerUserId, requestedByOfficerUserId, routedToAdminUserId, nowUtc);

    public void Approve(Guid deciderUserId, DateTime nowUtc)
    {
        if (Status != ApplicationAccessRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        Status = ApplicationAccessRequestStatus.Approved;
        DecidedByUserId = deciderUserId;
        DecidedAtUtc = nowUtc;
    }

    public void Reject(Guid deciderUserId, string? note, DateTime nowUtc)
    {
        if (Status != ApplicationAccessRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        Status = ApplicationAccessRequestStatus.Rejected;
        DecidedByUserId = deciderUserId;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }
}
