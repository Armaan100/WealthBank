namespace WealthBank.Domain.Entities;

/// <summary>TKT-05. "Initial priority is suggested by AI sentiment and urgency" - the AI assistant (AI-02) isn't built yet, so every ticket starts Medium and an agent sets the real value by hand (SetPriority) until AI-04/05 exist to suggest it automatically.</summary>
public enum TicketPriority
{
    Low,
    Medium,
    High,
    Urgent,
}
