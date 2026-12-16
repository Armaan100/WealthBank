using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Tickets;

public sealed class TicketService(
    AppDbContext dbContext, UserManager<ApplicationUser> userManager, INotificationService notificationService, IClock clock) : ITicketService
{
    public async Task<TicketActionOutcome> RaiseTicketAsync(
        Guid customerUserId, TicketCategory category, string subject, string description, Guid? linkedApplicationId, CancellationToken cancellationToken)
    {
        ProductApplication? linkedApplication = null;
        if (linkedApplicationId is not null)
        {
            linkedApplication = await dbContext.Applications.FindAsync([linkedApplicationId.Value], cancellationToken);
            if (linkedApplication is null || linkedApplication.CustomerUserId != customerUserId)
            {
                return TicketActionOutcome.Failure("Application not found.", 404);
            }
        }

        // TKT-01 extension: a KycDocuments ticket routes straight to the officer the
        // customer's KYC case is currently assigned to - a per-customer assignment,
        // deliberately independent of any specific application, so it takes priority
        // over the per-application routing below even on the (unusual) combination of
        // KycDocuments category + a linked application.
        Guid? preAssignedAgentUserId = null;
        if (category == TicketCategory.KycDocuments)
        {
            var customerProfile = await dbContext.CustomerProfiles
                .SingleOrDefaultAsync(p => p.UserId == customerUserId, cancellationToken);
            preAssignedAgentUserId = customerProfile?.AssignedKycOfficerUserId;
        }
        else
        {
            // Same reasoning, one level down: a ticket linked to a specific application
            // routes to whichever officer is already handling THAT application, so the
            // customer doesn't have to re-explain their case to whoever happens to pick
            // it up from the open queue. If the application isn't assigned to anyone yet,
            // there's no one to route to - falls back to the open queue like any other ticket.
            preAssignedAgentUserId = linkedApplication?.AssignedOfficerUserId;
        }

        var ticket = Ticket.Raise(customerUserId, category, subject, description, linkedApplicationId, preAssignedAgentUserId, clock.UtcNow);
        dbContext.Tickets.Add(ticket);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (preAssignedAgentUserId is not null)
        {
            await notificationService.NotifyTicketAssignedAsync(preAssignedAgentUserId.Value, ticket.Id, ticket.Subject, cancellationToken);
        }

        return TicketActionOutcome.Success(ticket.Id);
    }

    public async Task<IReadOnlyList<TicketSummary>> GetMyTicketsAsync(Guid customerUserId, CancellationToken cancellationToken)
    {
        return await dbContext.Tickets
            .Where(t => t.CustomerUserId == customerUserId)
            .OrderByDescending(t => t.UpdatedAtUtc)
            .Select(t => new TicketSummary(t.Id, t.Subject, t.Category, t.Status, t.Priority, t.CreatedAtUtc, t.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<TicketDetailResult?> GetTicketDetailAsync(
        Guid requestingUserId, bool requesterIsStaff, Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null || (!requesterIsStaff && ticket.CustomerUserId != requestingUserId))
        {
            return null;
        }

        var customerProfile = await dbContext.CustomerProfiles
            .SingleOrDefaultAsync(p => p.UserId == ticket.CustomerUserId, cancellationToken);
        var customerUser = await userManager.FindByIdAsync(ticket.CustomerUserId.ToString());
        var customerContext = new CustomerContextDto(customerProfile?.FullName ?? "Unknown", customerUser?.Email ?? "Unknown");

        LinkedApplicationSummaryDto? linkedApplication = null;
        if (ticket.LinkedApplicationId is not null)
        {
            var application = await dbContext.Applications.FindAsync([ticket.LinkedApplicationId.Value], cancellationToken);
            if (application is not null)
            {
                var product = await dbContext.Products.SingleOrDefaultAsync(p => p.Code == application.ProductCode, cancellationToken);
                linkedApplication = new LinkedApplicationSummaryDto(
                    application.Id, application.ReferenceNumber, product?.Name ?? application.ProductCode, application.Status);
            }
        }

        var senderNames = await ResolveSenderNamesAsync(ticket.Messages.Select(m => m.SenderUserId).Distinct(), cancellationToken);
        var messages = ticket.Messages
            .Where(m => requesterIsStaff || !m.IsInternalNote) // TKT-07: a customer never sees internal notes.
            .OrderBy(m => m.CreatedAtUtc)
            .Select(m => new TicketMessageDto(
                m.Id,
                m.SenderUserId,
                senderNames.GetValueOrDefault(m.SenderUserId, "Unknown"),
                m.SenderUserId == ticket.CustomerUserId,
                m.IsInternalNote,
                m.Body,
                m.CreatedAtUtc))
            .ToList();

        var canCustomerReply = ticket.Status != TicketStatus.Closed
            && (ticket.Status != TicketStatus.Resolved || clock.UtcNow - ticket.ResolvedAtUtc!.Value <= TimeSpan.FromDays(7));

        return new TicketDetailResult(
            ticket.Id,
            ticket.CustomerUserId,
            ticket.Category,
            ticket.Subject,
            ticket.Status,
            ticket.Priority,
            ticket.AssignedAgentUserId,
            linkedApplication,
            customerContext,
            messages,
            ticket.CreatedAtUtc,
            ticket.UpdatedAtUtc,
            ticket.ResolvedAtUtc,
            ticket.ClosedAtUtc,
            canCustomerReply);
    }

    public async Task<TicketActionOutcome> AddCustomerMessageAsync(Guid customerUserId, Guid ticketId, string body, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null || ticket.CustomerUserId != customerUserId)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.AddCustomerMessage(customerUserId, body, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (ticket.AssignedAgentUserId is not null)
        {
            await notificationService.NotifyCustomerRepliedToTicketAsync(ticket.AssignedAgentUserId.Value, ticketId, ticket.Subject, cancellationToken);
        }

        return TicketActionOutcome.Success();
    }

    public async Task<TicketActionOutcome> AddAgentMessageAsync(
        Guid agentUserId, Guid ticketId, string body, bool isInternalNote, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.AddAgentMessage(agentUserId, body, isInternalNote, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // TKT-06: only a real reply the customer can see counts as "the agent replied."
        if (!isInternalNote)
        {
            await notificationService.NotifyTicketAgentRepliedAsync(ticket.CustomerUserId, ticketId, ticket.Subject, cancellationToken);
        }

        return TicketActionOutcome.Success();
    }

    public async Task<TicketActionOutcome> PickUpAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.PickUp(agentUserId, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return TicketActionOutcome.Success();
    }

    public async Task<TicketActionOutcome> ResolveAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.Resolve(agentUserId, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyTicketResolvedAsync(ticket.CustomerUserId, ticketId, ticket.Subject, cancellationToken);

        return TicketActionOutcome.Success();
    }

    public async Task<TicketActionOutcome> CloseAsync(Guid agentUserId, Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.Close(clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return TicketActionOutcome.Success();
    }

    public async Task<TicketActionOutcome> SetPriorityAsync(Guid agentUserId, Guid ticketId, TicketPriority priority, CancellationToken cancellationToken)
    {
        var ticket = await dbContext.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
        {
            return TicketActionOutcome.Failure("Ticket not found.", 404);
        }

        try
        {
            ticket.SetPriority(priority, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return TicketActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return TicketActionOutcome.Success();
    }

    public async Task<IReadOnlyList<TicketQueueEntry>> GetQueueAsync(Guid agentUserId, TicketQueueFilter filter, CancellationToken cancellationToken)
    {
        var query = dbContext.Tickets.Where(t => t.Status != TicketStatus.Closed);

        if (filter.Status is not null)
        {
            query = query.Where(t => t.Status == filter.Status);
        }

        if (filter.Priority is not null)
        {
            query = query.Where(t => t.Priority == filter.Priority);
        }

        if (filter.Category is not null)
        {
            query = query.Where(t => t.Category == filter.Category);
        }

        if (filter.AssignedToMeOnly)
        {
            query = query.Where(t => t.AssignedAgentUserId == agentUserId);
        }

        var tickets = await query.ToListAsync(cancellationToken);
        var profiles = await dbContext.CustomerProfiles
            .Where(p => tickets.Select(t => t.CustomerUserId).Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        return tickets
            .OrderByDescending(t => t.Priority)
            .ThenBy(t => t.UpdatedAtUtc)
            .Select(t => new TicketQueueEntry(
                t.Id,
                t.Subject,
                t.Category,
                t.Status,
                t.Priority,
                t.CustomerUserId,
                profiles.TryGetValue(t.CustomerUserId, out var profile) ? profile.FullName : "Unknown",
                t.AssignedAgentUserId,
                t.UpdatedAtUtc))
            .ToList();
    }

    private async Task<Dictionary<Guid, string>> ResolveSenderNamesAsync(IEnumerable<Guid> senderUserIds, CancellationToken cancellationToken)
    {
        var ids = senderUserIds.ToList();
        var profiles = await dbContext.CustomerProfiles
            .Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.FullName, cancellationToken);

        var names = new Dictionary<Guid, string>(profiles);
        foreach (var id in ids.Except(names.Keys))
        {
            var user = await userManager.FindByIdAsync(id.ToString());
            names[id] = user?.Email ?? "Unknown";
        }

        return names;
    }
}
