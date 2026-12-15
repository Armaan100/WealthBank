using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Notifications;

/// <summary>NOTIF-01..05. See INotificationService's doc comment for the overall design.</summary>
public sealed class NotificationService(
    AppDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IEmailQueue emailQueue,
    IHubContext<NotificationsHub> hub,
    IClock clock) : INotificationService
{
    public Task NotifyKycSubmittedAsync(Guid customerUserId, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "KYC submitted",
            "Your KYC documents are now with an officer for review.",
            "/kyc",
            "Your KYC submission has been received",
            "<p>Your KYC documents are now with an officer for review. Log in to check their status.</p>",
            cancellationToken);

    public Task NotifyKycVerifiedAsync(Guid customerUserId, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "KYC verified",
            "Your KYC is verified. You can now apply for any product.",
            "/kyc",
            "Your KYC has been verified",
            "<p>Your KYC is verified. You can now apply for any product.</p>",
            cancellationToken);

    public Task NotifyKycRejectedAsync(Guid customerUserId, string documentType, string reason, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "KYC document rejected",
            $"Your {documentType} was rejected: {reason} Please re-upload it.",
            "/kyc",
            "A KYC document needs your attention",
            "<p>One of your KYC documents was rejected. Log in to see why and re-upload it.</p>",
            cancellationToken);

    public Task NotifyKycReverificationRequiredAsync(Guid customerUserId, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Address proof needs re-verification",
            "Your address changed, so your address proof needs to be verified again.",
            "/kyc",
            "Please re-verify your address proof",
            "<p>You recently changed your address. Please re-upload your address proof so it can be re-verified.</p>",
            cancellationToken);

    public async Task NotifyNewKycSubmissionInQueueAsync(CancellationToken cancellationToken)
    {
        var officers = await userManager.GetUsersInRoleAsync(RoleNames.Officer);
        foreach (var officer in officers)
        {
            await NotifyStaffAsync(officer.Id, "New KYC submission", "A customer's KYC is waiting for review.", "/officer/kyc", cancellationToken);
        }
    }

    public Task NotifyApplicationSubmittedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string productName, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Application submitted",
            $"Your {productName} application {referenceNumber} has been submitted.",
            $"/applications/{applicationId}",
            $"Your application {referenceNumber} has been submitted",
            $"<p>Your application {referenceNumber} has been submitted. Log in to view its status.</p>",
            cancellationToken);

    public Task NotifyApplicationPickedUpAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Application under review",
            $"Your application {referenceNumber} is now under review.",
            $"/applications/{applicationId}",
            $"Your application {referenceNumber} has been updated",
            $"<p>Your application {referenceNumber} is now under review. Log in to view.</p>",
            cancellationToken);

    public Task NotifyDocumentsRequiredAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string comment, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Documents required",
            $"Application {referenceNumber}: {comment}",
            $"/applications/{applicationId}",
            $"Action needed on application {referenceNumber}",
            $"<p>Your application {referenceNumber} needs more documents. Log in to view what's needed.</p>",
            cancellationToken);

    public Task NotifyApplicationApprovedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Application approved",
            $"Your application {referenceNumber} has been approved.",
            $"/applications/{applicationId}",
            $"Your application {referenceNumber} has been approved",
            $"<p>Congratulations - your application {referenceNumber} has been approved. Log in to view.</p>",
            cancellationToken);

    public Task NotifyApplicationRejectedAsync(
        Guid customerUserId, Guid applicationId, string referenceNumber, string reason, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Application not approved",
            $"Application {referenceNumber}: {reason}",
            $"/applications/{applicationId}",
            $"Your application {referenceNumber} has been updated",
            $"<p>Your application {referenceNumber} has been updated. Log in to view.</p>",
            cancellationToken);

    public Task NotifyDraftExpiringSoonAsync(
        Guid customerUserId, Guid applicationId, string productName, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Draft expiring soon",
            $"Your draft {productName} application will expire in 3 days unless you finish it.",
            $"/applications/{applicationId}",
            "Your draft application is expiring soon",
            "<p>One of your draft applications will expire in 3 days unless you finish and submit it. Log in to continue.</p>",
            cancellationToken);

    public Task NotifyCustomerResubmittedAsync(
        Guid assignedOfficerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            assignedOfficerUserId,
            "Documents resubmitted",
            $"The customer resubmitted documents for application {referenceNumber}.",
            $"/officer/applications/{applicationId}",
            cancellationToken);

    public async Task NotifySlaBreachAsync(
        Guid? assignedOfficerUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken)
    {
        var title = "SLA breach";
        var body = $"Application {referenceNumber} has been waiting more than 48 hours.";
        var link = $"/officer/applications/{applicationId}";

        if (assignedOfficerUserId is not null)
        {
            await NotifyStaffAsync(assignedOfficerUserId.Value, title, body, link, cancellationToken);
            return;
        }

        var officers = await userManager.GetUsersInRoleAsync(RoleNames.Officer);
        foreach (var officer in officers)
        {
            await NotifyStaffAsync(officer.Id, title, body, link, cancellationToken);
        }
    }

    public async Task NotifyPasswordChangedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await NotifyCustomerAsync(
            userId,
            "Password changed",
            "Your password was just changed. If this wasn't you, contact support immediately.",
            null,
            "Your WealthBank password was changed",
            "<p>Your password was just changed. If this wasn't you, contact support immediately - every device has been logged out.</p>",
            cancellationToken);
    }

    public Task NotifyTicketAgentRepliedAsync(Guid customerUserId, Guid ticketId, string subject, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "New reply on your ticket",
            $"An agent replied to your ticket \"{subject}\".",
            $"/tickets/{ticketId}",
            "You have a new reply on your support ticket",
            $"<p>An agent replied to your ticket \"{subject}\". Log in to view.</p>",
            cancellationToken);

    public Task NotifyTicketResolvedAsync(Guid customerUserId, Guid ticketId, string subject, CancellationToken cancellationToken) =>
        NotifyCustomerAsync(
            customerUserId,
            "Ticket resolved",
            $"Your ticket \"{subject}\" has been resolved.",
            $"/tickets/{ticketId}",
            "Your support ticket has been resolved",
            $"<p>Your ticket \"{subject}\" has been resolved. Log in to view, or reply within 7 days to reopen it.</p>",
            cancellationToken);

    public Task NotifyCustomerRepliedToTicketAsync(Guid assignedAgentUserId, Guid ticketId, string subject, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            assignedAgentUserId,
            "Customer replied",
            $"The customer replied to ticket \"{subject}\".",
            $"/tickets/{ticketId}",
            cancellationToken);

    public Task NotifyTicketAssignedAsync(Guid assigneeUserId, Guid ticketId, string subject, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            assigneeUserId,
            "New ticket routed to you",
            $"A customer raised a KYC question for you: \"{subject}\".",
            $"/tickets/{ticketId}",
            cancellationToken);

    public Task NotifyKycAssignedAsync(Guid assigneeUserId, Guid customerUserId, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            assigneeUserId,
            "KYC case assigned to you",
            "A customer's KYC case has been assigned to you for review.",
            $"/officer/kyc/{customerUserId}",
            cancellationToken);

    public Task NotifyKycAccessRequestedAsync(
        Guid routedToAdminUserId, Guid customerUserId, string requestingOfficerEmail, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            routedToAdminUserId,
            "KYC access request",
            $"{requestingOfficerEmail} requested access to review a customer's KYC case.",
            "/admin/kyc-access-requests",
            cancellationToken);

    public Task NotifyKycAccessDecidedAsync(
        Guid requestingOfficerUserId, Guid customerUserId, bool approved, string? note, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            requestingOfficerUserId,
            approved ? "KYC access request approved" : "KYC access request declined",
            approved
                ? "Your request to review this customer's KYC case was approved."
                : note is null ? "Your request to review this customer's KYC case was declined." : $"Your request was declined: {note}",
            approved ? $"/officer/kyc/{customerUserId}" : "/officer/kyc",
            cancellationToken);

    public Task NotifyApplicationAssignedAsync(Guid assigneeUserId, Guid applicationId, string referenceNumber, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            assigneeUserId,
            "Application assigned to you",
            $"Application {referenceNumber} has been assigned to you for review.",
            $"/officer/applications/{applicationId}",
            cancellationToken);

    public Task NotifyApplicationAccessRequestedAsync(
        Guid routedToAdminUserId, Guid applicationId, string requestingOfficerEmail, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            routedToAdminUserId,
            "Application access request",
            $"{requestingOfficerEmail} requested access to review an application.",
            "/admin/application-access-requests",
            cancellationToken);

    public Task NotifyApplicationAccessDecidedAsync(
        Guid requestingOfficerUserId, Guid applicationId, bool approved, string? note, CancellationToken cancellationToken) =>
        NotifyStaffAsync(
            requestingOfficerUserId,
            approved ? "Application access request approved" : "Application access request declined",
            approved
                ? "Your request to review this application was approved."
                : note is null ? "Your request to review this application was declined." : $"Your request was declined: {note}",
            approved ? $"/officer/applications/{applicationId}" : "/officer/applications",
            cancellationToken);

    public async Task<IReadOnlyList<NotificationDto>> GetMyNotificationsAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(n => n.RecipientUserId == userId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(50)
            .Select(n => new NotificationDto(n.Id, n.Title, n.Body, n.Link, n.IsRead, n.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken) =>
        await dbContext.Notifications.CountAsync(n => n.RecipientUserId == userId && !n.IsRead, cancellationToken);

    public async Task<bool> MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = await dbContext.Notifications
            .SingleOrDefaultAsync(n => n.Id == notificationId && n.RecipientUserId == userId, cancellationToken);
        if (notification is null)
        {
            return false;
        }

        notification.MarkRead(clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task MarkAllAsReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var unread = await dbContext.Notifications
            .Where(n => n.RecipientUserId == userId && !n.IsRead)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        foreach (var notification in unread)
        {
            notification.MarkRead(now);
        }

        if (unread.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>NOTIF-02: every customer-facing event goes on BOTH channels - no preferences, no opt-out.</summary>
    private async Task NotifyCustomerAsync(
        Guid recipientUserId,
        string title,
        string body,
        string? link,
        string emailSubject,
        string emailHtmlBody,
        CancellationToken cancellationToken)
    {
        await WriteAndPushAsync(recipientUserId, title, body, link, cancellationToken);

        var user = await userManager.FindByIdAsync(recipientUserId.ToString());
        if (user?.Email is not null)
        {
            emailQueue.Enqueue(new QueuedEmail(user.Email, emailSubject, emailHtmlBody));
        }
    }

    /// <summary>§7: staff notifications are in-app only - never enqueues an email.</summary>
    private Task NotifyStaffAsync(Guid recipientUserId, string title, string body, string? link, CancellationToken cancellationToken) =>
        WriteAndPushAsync(recipientUserId, title, body, link, cancellationToken);

    private async Task WriteAndPushAsync(Guid recipientUserId, string title, string body, string? link, CancellationToken cancellationToken)
    {
        var notification = Notification.Create(recipientUserId, title, body, link, clock.UtcNow);
        dbContext.Notifications.Add(notification);
        await dbContext.SaveChangesAsync(cancellationToken);

        // NOTIF-03. Best-effort: a disconnected client just won't get the
        // push and will see it next time GetMyNotificationsAsync is called -
        // the row above is already the source of truth, this is only the
        // "don't make them wait for it" convenience on top.
        await hub.Clients.Group(recipientUserId.ToString()).SendAsync(
            "notification",
            new NotificationDto(notification.Id, notification.Title, notification.Body, notification.Link, notification.IsRead, notification.CreatedAtUtc),
            cancellationToken);
    }
}
