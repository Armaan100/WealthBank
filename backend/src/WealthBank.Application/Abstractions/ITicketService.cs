using WealthBank.Domain.Entities;

namespace WealthBank.Application.Abstractions;

/// <summary>TKT-01..07.</summary>
public interface ITicketService
{
    /// <summary>TKT-01. If linkedApplicationId is given, it must belong to this customer.</summary>
    Task<TicketActionOutcome> RaiseTicketAsync(
        Guid customerUserId, TicketCategory category, string subject, string description, Guid? linkedApplicationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TicketSummary>> GetMyTicketsAsync(Guid customerUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Works for the ticket's own customer, or any Agent/Admin. BR-08: the
    /// linked application and customer-profile fields in the result are
    /// already the minimal "status only, no documents" shape - safe to
    /// show either audience without further redaction here.
    /// </summary>
    Task<TicketDetailResult?> GetTicketDetailAsync(Guid requestingUserId, bool requesterIsStaff, Guid ticketId, CancellationToken cancellationToken);

    /// <summary>TKT-02. Also how TKT-03's "reopen a Resolved ticket within 7 days" happens - no separate endpoint.</summary>
    Task<TicketActionOutcome> AddCustomerMessageAsync(Guid customerUserId, Guid ticketId, string body, CancellationToken cancellationToken);

    /// <summary>TKT-02/TKT-07.</summary>
    Task<TicketActionOutcome> AddAgentMessageAsync(
        Guid agentUserId, Guid ticketId, string body, bool isInternalNote, CancellationToken cancellationToken);

    Task<TicketActionOutcome> PickUpAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken);

    Task<TicketActionOutcome> ResolveAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken);

    Task<TicketActionOutcome> CloseAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken);

    /// <summary>TKT-05.</summary>
    Task<TicketActionOutcome> SetPriorityAsync(Guid agentUserId, Guid ticketId, TicketPriority priority, CancellationToken cancellationToken);

    /// <summary>TKT-04.</summary>
    Task<IReadOnlyList<TicketQueueEntry>> GetQueueAsync(Guid agentUserId, TicketQueueFilter filter, CancellationToken cancellationToken);
}

public sealed record TicketActionOutcome(bool Succeeded, string? Error, int StatusCode, Guid? TicketId = null)
{
    public static TicketActionOutcome Success(Guid? ticketId = null) => new(true, null, 200, ticketId);

    public static TicketActionOutcome Failure(string error, int statusCode) => new(false, error, statusCode);
}

public sealed record TicketSummary(
    Guid Id, string Subject, TicketCategory Category, TicketStatus Status, TicketPriority Priority, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);

public sealed record TicketMessageDto(
    Guid Id, Guid SenderUserId, string SenderName, bool IsFromCustomer, bool IsInternalNote, string Body, DateTime CreatedAtUtc);

/// <summary>BR-08: "application status", not the full application - no snapshot, no documents.</summary>
public sealed record LinkedApplicationSummaryDto(Guid Id, string? ReferenceNumber, string ProductName, ApplicationStatus Status);

/// <summary>BR-08: "profile summary" - just enough to address the customer by name, nothing a KYC document would contain.</summary>
public sealed record CustomerContextDto(string FullName, string Email);

public sealed record TicketDetailResult(
    Guid Id,
    Guid CustomerUserId,
    TicketCategory Category,
    string Subject,
    TicketStatus Status,
    TicketPriority Priority,
    Guid? AssignedAgentUserId,
    LinkedApplicationSummaryDto? LinkedApplication,
    CustomerContextDto CustomerContext,
    IReadOnlyList<TicketMessageDto> Messages,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? ResolvedAtUtc,
    DateTime? ClosedAtUtc,
    bool CanCustomerReply);

public sealed record TicketQueueFilter(TicketStatus? Status, TicketPriority? Priority, TicketCategory? Category, bool AssignedToMeOnly);

public sealed record TicketQueueEntry(
    Guid Id,
    string Subject,
    TicketCategory Category,
    TicketStatus Status,
    TicketPriority Priority,
    Guid CustomerUserId,
    string CustomerFullName,
    Guid? AssignedAgentUserId,
    DateTime UpdatedAtUtc);
