namespace WealthBank.Domain.Entities;

/// <summary>TKT-02's threaded conversation. TKT-07: a message with IsInternalNote is written by an agent and never shown to the customer - enforced in the Application layer's response shape, mirroring how a KYC rejection's internal reason stays officer-only.</summary>
public sealed class TicketMessage
{
    public Guid Id { get; private set; }

    public Guid TicketId { get; private set; }

    public Guid SenderUserId { get; private set; }

    public string Body { get; private set; }

    public bool IsInternalNote { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private TicketMessage()
    {
        Body = string.Empty;
    }

    public TicketMessage(Guid ticketId, Guid senderUserId, string body, bool isInternalNote, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        TicketId = ticketId;
        SenderUserId = senderUserId;
        Body = body;
        IsInternalNote = isInternalNote;
        CreatedAtUtc = nowUtc;
    }
}
