namespace WealthBank.Domain.Entities;

/// <summary>AI-01/02/04 are produced together as one "Insights" call; AI-03 (suggested reply) is its own call, "Reply".</summary>
public enum AiInsightKind
{
    Insights,
    Reply,
}
