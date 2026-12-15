namespace WealthBank.Domain.Entities;

/// <summary>AI-08: an agent's 👍/👎 on one AiInsight, for quality reporting.</summary>
public sealed class AiFeedback
{
    public Guid Id { get; private set; }

    public Guid AiInsightId { get; private set; }

    public Guid AgentUserId { get; private set; }

    public bool IsHelpful { get; private set; }

    public string? Comment { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private AiFeedback()
    {
    }

    public AiFeedback(Guid aiInsightId, Guid agentUserId, bool isHelpful, string? comment, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        AiInsightId = aiInsightId;
        AgentUserId = agentUserId;
        IsHelpful = isHelpful;
        Comment = comment;
        CreatedAtUtc = nowUtc;
    }
}
