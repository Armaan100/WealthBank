using WealthBank.Domain.Entities;

namespace WealthBank.Application.Abstractions;

/// <summary>AI-01..04, AI-07, AI-08.</summary>
public interface IAiAssistantService
{
    /// <summary>
    /// AI-01 (summary), AI-02 (overall sentiment + trend), AI-04 (next-best
    /// actions). Cached by a hash of the ticket thread + context pack
    /// (AiInsight.InputHash) - forceRefresh skips that cache.
    /// </summary>
    Task<AiInsightsOutcome> GetInsightsAsync(Guid requestingUserId, Guid ticketId, bool forceRefresh, CancellationToken cancellationToken);

    /// <summary>AI-03: a draft reply in the requested tone. Never cached - always a fresh generation.</summary>
    Task<AiReplyOutcome> GetSuggestedReplyAsync(Guid requestingUserId, Guid ticketId, ReplyTone tone, CancellationToken cancellationToken);

    /// <summary>AI-08.</summary>
    Task<AiActionOutcome> SubmitFeedbackAsync(
        Guid agentUserId, Guid aiInsightId, bool isHelpful, string? comment, CancellationToken cancellationToken);
}

public enum ReplyTone
{
    Empathetic,
    Concise,
    Formal,
}

public enum SentimentLabel
{
    Positive,
    Neutral,
    Negative,
    VeryNegative,
}

public enum UrgencyLevel
{
    Low,
    Medium,
    High,
    Urgent,
}

public sealed record AiActionOutcome(bool Succeeded, string? Error, int StatusCode)
{
    public static AiActionOutcome Success() => new(true, null, 200);

    public static AiActionOutcome Failure(string error, int statusCode) => new(false, error, statusCode);
}

public sealed record NextBestActionDto(NextBestActionType Type, string Rationale, string? Params);

public sealed record SentimentPoint(DateTime AtUtc, SentimentLabel Label, double Score);

public sealed record AiInsightsDto(
    Guid InsightId,
    IReadOnlyList<string> Summary,
    SentimentLabel OverallSentiment,
    UrgencyLevel Urgency,
    IReadOnlyList<SentimentPoint> SentimentTrend,
    IReadOnlyList<NextBestActionDto> NextBestActions,
    bool FromCache);

/// <summary>
/// AI-07: when Succeeded is false, this is the "AI unavailable" case -
/// provider failure, timeout, refusal, or output that failed schema
/// validation. The caller shows a friendly message and keeps working; it is
/// never surfaced as a 500 to the agent.
/// </summary>
public sealed record AiInsightsOutcome(bool Succeeded, string? Error, int StatusCode, AiInsightsDto? Insights)
{
    public static AiInsightsOutcome Success(AiInsightsDto insights) => new(true, null, 200, insights);

    public static AiInsightsOutcome Failure(string error, int statusCode) => new(false, error, statusCode, null);
}

public sealed record AiReplyDto(Guid InsightId, string Draft, IReadOnlyList<string> UsedFacts);

public sealed record AiReplyOutcome(bool Succeeded, string? Error, int StatusCode, AiReplyDto? Reply)
{
    public static AiReplyOutcome Success(AiReplyDto reply) => new(true, null, 200, reply);

    public static AiReplyOutcome Failure(string error, int statusCode) => new(false, error, statusCode, null);
}
