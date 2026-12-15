namespace WealthBank.Domain.Entities;

/// <summary>
/// AI-01/02/03/04/07's cached result of one AI call on a ticket. ResultJson
/// is already-validated structured output (AI-07) - never raw/untrusted
/// model text - so callers can deserialize it without re-checking it.
/// InputHash lets a repeat "open ticket" / "click refresh" with nothing new
/// in the thread return instantly with no extra LLM cost.
/// </summary>
public sealed class AiInsight
{
    public Guid Id { get; private set; }

    public Guid TicketId { get; private set; }

    public AiInsightKind Kind { get; private set; }

    public string ResultJson { get; private set; }

    public string InputHash { get; private set; }

    public string Model { get; private set; }

    public int InputTokens { get; private set; }

    public int OutputTokens { get; private set; }

    public int LatencyMs { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private AiInsight()
    {
        ResultJson = string.Empty;
        InputHash = string.Empty;
        Model = string.Empty;
    }

    public AiInsight(
        Guid ticketId, AiInsightKind kind, string resultJson, string inputHash, string model,
        int inputTokens, int outputTokens, int latencyMs, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        TicketId = ticketId;
        Kind = kind;
        ResultJson = resultJson;
        InputHash = inputHash;
        Model = model;
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
        LatencyMs = latencyMs;
        CreatedAtUtc = nowUtc;
    }
}
