namespace WealthBank.Domain.Entities;

/// <summary>TKT-03's state machine.</summary>
public enum TicketStatus
{
    Open,
    InProgress,
    AwaitingCustomer,
    Resolved,
    Closed,
}
