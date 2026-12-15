namespace WealthBank.Domain.Entities;

/// <summary>
/// TKT-01..07. One customer's support ticket. §5's state machine (not
/// drawn in the requirements doc as its own diagram, but TKT-03 states it
/// in words) is enforced only here, the same pattern as ProductApplication.
/// </summary>
public sealed class Ticket
{
    public Guid Id { get; private set; }

    public Guid CustomerUserId { get; private set; }

    public TicketCategory Category { get; private set; }

    public string Subject { get; private set; }

    public TicketStatus Status { get; private set; }

    public TicketPriority Priority { get; private set; }

    /// <summary>TKT-01: "optional linked application." No formal FK - a loose reference, the same pattern ProductApplication.ProductCode uses for Product.</summary>
    public Guid? LinkedApplicationId { get; private set; }

    public Guid? AssignedAgentUserId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DateTime? ResolvedAtUtc { get; private set; }

    public DateTime? ClosedAtUtc { get; private set; }

    private readonly List<TicketMessage> messages = [];

    public IReadOnlyList<TicketMessage> Messages => messages.AsReadOnly();

    private Ticket()
    {
        Subject = string.Empty;
    }

    private Ticket(
        Guid id, Guid customerUserId, TicketCategory category, string subject, Guid? linkedApplicationId, DateTime nowUtc)
    {
        Id = id;
        CustomerUserId = customerUserId;
        Category = category;
        Subject = subject;
        Status = TicketStatus.Open;
        Priority = TicketPriority.Medium; // TKT-05: AI-suggested priority isn't built yet - see TicketPriority's doc comment.
        LinkedApplicationId = linkedApplicationId;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// TKT-01: the description is simply the thread's first message, not a separate field - there's nothing a "description" is that a message isn't.
    /// preAssignedAgentUserId routes a KycDocuments ticket straight to the officer the customer's case is already assigned to,
    /// instead of leaving it for the general queue to pick up - the same per-case assignment KYC review uses.
    /// </summary>
    public static Ticket Raise(
        Guid customerUserId, TicketCategory category, string subject, string description, Guid? linkedApplicationId,
        Guid? preAssignedAgentUserId, DateTime nowUtc)
    {
        var ticket = new Ticket(Guid.NewGuid(), customerUserId, category, subject, linkedApplicationId, nowUtc)
        {
            AssignedAgentUserId = preAssignedAgentUserId,
        };
        ticket.messages.Add(new TicketMessage(ticket.Id, customerUserId, description, isInternalNote: false, nowUtc));
        return ticket;
    }

    /// <summary>TKT-04's explicit "assign to self" before working a ticket, independent of actually replying yet.</summary>
    public void PickUp(Guid agentUserId, DateTime nowUtc)
    {
        if (Status != TicketStatus.Open)
        {
            throw new InvalidOperationException($"Cannot pick up a ticket in status {Status}.");
        }

        AssignedAgentUserId = agentUserId;
        Status = TicketStatus.InProgress;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>TKT-02/TKT-07. A non-internal reply puts the ball back in the customer's court (AwaitingCustomer); an internal note never changes status - it's not part of the conversation the customer sees at all.</summary>
    public void AddAgentMessage(Guid agentUserId, string body, bool isInternalNote, DateTime nowUtc)
    {
        if (Status is TicketStatus.Closed)
        {
            throw new InvalidOperationException("This ticket is closed.");
        }

        AssignedAgentUserId ??= agentUserId; // a reply without an explicit PickUp() first still counts as taking it on.
        messages.Add(new TicketMessage(Id, agentUserId, body, isInternalNote, nowUtc));

        if (!isInternalNote && Status is not TicketStatus.Resolved)
        {
            Status = TicketStatus.AwaitingCustomer;
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>TKT-02/TKT-03's reopen rule: a reply to a Resolved ticket within 7 days reopens it; past that window (or once Closed) the customer must raise a new ticket instead.</summary>
    public void AddCustomerMessage(Guid customerUserId, string body, DateTime nowUtc)
    {
        if (Status == TicketStatus.Closed)
        {
            throw new InvalidOperationException("This ticket is closed. Please raise a new ticket.");
        }

        if (Status == TicketStatus.Resolved)
        {
            if (nowUtc - ResolvedAtUtc!.Value > TimeSpan.FromDays(7))
            {
                throw new InvalidOperationException("This ticket was resolved more than 7 days ago. Please raise a new ticket.");
            }

            Status = TicketStatus.InProgress; // reopened
            ResolvedAtUtc = null;
        }
        else if (Status == TicketStatus.AwaitingCustomer)
        {
            Status = TicketStatus.InProgress; // their turn is done, back to the agent
        }

        messages.Add(new TicketMessage(Id, customerUserId, body, isInternalNote: false, nowUtc));
        UpdatedAtUtc = nowUtc;
    }

    public void Resolve(Guid agentUserId, DateTime nowUtc)
    {
        if (Status is not (TicketStatus.InProgress or TicketStatus.AwaitingCustomer))
        {
            throw new InvalidOperationException($"Cannot resolve a ticket in status {Status}.");
        }

        AssignedAgentUserId ??= agentUserId;
        Status = TicketStatus.Resolved;
        ResolvedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Close(DateTime nowUtc)
    {
        if (Status != TicketStatus.Resolved)
        {
            throw new InvalidOperationException($"Cannot close a ticket in status {Status}.");
        }

        Status = TicketStatus.Closed;
        ClosedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>TKT-05: an agent can override the (currently always-Medium) priority at any point before the ticket is closed.</summary>
    public void SetPriority(TicketPriority priority, DateTime nowUtc)
    {
        if (Status == TicketStatus.Closed)
        {
            throw new InvalidOperationException("Cannot change the priority of a closed ticket.");
        }

        Priority = priority;
        UpdatedAtUtc = nowUtc;
    }
}
