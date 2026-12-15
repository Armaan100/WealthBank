namespace WealthBank.Application.Abstractions;

/// <summary>
/// NOTIF-01..05. One explicit method per real event in §7's matrix, rather
/// than a generic Notify(eventType, payload) dispatcher - this app has no
/// domain-event bus (MediatR et al. would be infrastructure for a single
/// consumer type), so each feature service calls the matching method here
/// at the exact point its own state actually changes. Every method: writes
/// an in-app Notification row (NOTIF-01), pushes it over SignalR to any
/// connected client (NOTIF-03), and enqueues the email twin (NOTIF-04/05) -
/// never sends the email inline, so a slow/down mail server can't make the
/// business action itself slower or fail.
/// </summary>
public interface INotificationService
{
    Task NotifyKycSubmittedAsync(Guid customerUserId, CancellationToken cancellationToken);

    Task NotifyKycVerifiedAsync(Guid customerUserId, CancellationToken cancellationToken);

    Task NotifyKycRejectedAsync(Guid customerUserId, string documentType, string reason, CancellationToken cancellationToken);

    Task NotifyKycReverificationRequiredAsync(Guid customerUserId, CancellationToken cancellationToken);

    /// <summary>§7: "New KYC submission in queue" -> every Officer, in-app only.</summary>
    Task NotifyNewKycSubmissionInQueueAsync(CancellationToken cancellationToken);

    Task NotifyApplicationSubmittedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string productName, CancellationToken cancellationToken);

    Task NotifyApplicationPickedUpAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken);

    Task NotifyDocumentsRequiredAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string comment, CancellationToken cancellationToken);

    Task NotifyApplicationApprovedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken);

    Task NotifyApplicationRejectedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string reason, CancellationToken cancellationToken);

    Task NotifyDraftExpiringSoonAsync(
        Guid customerUserId, Guid applicationId, string productName, CancellationToken cancellationToken);

    /// <summary>§7: "Customer resubmitted documents" -> the Assigned Officer, in-app only.</summary>
    Task NotifyCustomerResubmittedAsync(
        Guid assignedOfficerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken);

    /// <summary>§7: "SLA breach (> 48h)" -> Officers, in-app only. Notifies the assigned officer if there is one, otherwise every Officer.</summary>
    Task NotifySlaBreachAsync(Guid? assignedOfficerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken);

    Task NotifyPasswordChangedAsync(Guid userId, CancellationToken cancellationToken);

    Task NotifyTicketAgentRepliedAsync(Guid customerUserId, Guid ticketId, string subject, CancellationToken cancellationToken);

    Task NotifyTicketResolvedAsync(Guid customerUserId, Guid ticketId, string subject, CancellationToken cancellationToken);

    /// <summary>§7: "Customer replied to ticket" -> the Assigned Agent, in-app only.</summary>
    Task NotifyCustomerRepliedToTicketAsync(Guid assignedAgentUserId, Guid ticketId, string subject, CancellationToken cancellationToken);

    /// <summary>A KycDocuments ticket was auto-routed to this officer because the customer's case is assigned to them - in-app only.</summary>
    Task NotifyTicketAssignedAsync(Guid assigneeUserId, Guid ticketId, string subject, CancellationToken cancellationToken);

    /// <summary>A customer's KYC case was pushed directly to this Officer/SubAdmin/Admin - in-app only (not the customer's business).</summary>
    Task NotifyKycAssignedAsync(Guid assigneeUserId, Guid customerUserId, CancellationToken cancellationToken);

    /// <summary>An Officer requested access to one customer's case - notifies whichever Admin/SubAdmin created that Officer, in-app only.</summary>
    Task NotifyKycAccessRequestedAsync(Guid routedToAdminUserId, Guid customerUserId, string requestingOfficerEmail, CancellationToken cancellationToken);

    /// <summary>The Officer's per-case access request was approved or rejected - in-app only.</summary>
    Task NotifyKycAccessDecidedAsync(Guid requestingOfficerUserId, Guid customerUserId, bool approved, string? note, CancellationToken cancellationToken);

    /// <summary>An application was pushed directly to this Officer/SubAdmin/Admin - in-app only.</summary>
    Task NotifyApplicationAssignedAsync(Guid assigneeUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken);

    /// <summary>An Officer requested access to one application - notifies whichever Admin/SubAdmin created that Officer, in-app only.</summary>
    Task NotifyApplicationAccessRequestedAsync(
        Guid routedToAdminUserId, Guid applicationId, string requestingOfficerEmail, CancellationToken cancellationToken);

    /// <summary>The Officer's per-application access request was approved or rejected - in-app only.</summary>
    Task NotifyApplicationAccessDecidedAsync(
        Guid requestingOfficerUserId, Guid applicationId, bool approved, string? note, CancellationToken cancellationToken);

    /// <summary>NOTIF-01: the bell icon's list, newest first.</summary>
    Task<IReadOnlyList<NotificationDto>> GetMyNotificationsAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Marks one notification read. A no-op (not an error) if it's already read or doesn't belong to this user - returns false only when the notification doesn't exist at all for this user.</summary>
    Task<bool> MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);

    Task MarkAllAsReadAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record NotificationDto(Guid Id, string Title, string Body, string? Link, bool IsRead, DateTime CreatedAtUtc);
