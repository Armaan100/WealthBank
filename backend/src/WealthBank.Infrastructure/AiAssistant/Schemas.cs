namespace WealthBank.Infrastructure.AiAssistant;

/// <summary>
/// AI-07's JSON Schemas, one per call shape (docs/02-architecture.md
/// §8.2's "Message sentiment" / "Ticket insights" rows - we combine
/// summary+sentiment+next-best-actions into one "Insights" call). These are
/// what we ASK the provider for; the real safety guarantee is deserializing
/// the result into the strict records/enums in AiAssistantService.
/// </summary>
public static class Schemas
{
    public const string InsightsName = "ticket_insights";

    public const string Insights = """
    {
      "type": "object",
      "properties": {
        "summary": {
          "type": "array",
          "description": "3-5 bullet points: the issue, what's been tried, what the customer wants, open questions.",
          "items": { "type": "string" },
          "minItems": 3,
          "maxItems": 5
        },
        "overallSentiment": {
          "type": "string",
          "enum": ["Positive", "Neutral", "Negative", "VeryNegative"]
        },
        "urgency": {
          "type": "string",
          "enum": ["Low", "Medium", "High", "Urgent"]
        },
        "sentimentTrend": {
          "type": "array",
          "description": "One entry per customer message in the thread, in order. Never empty - there is always at least one customer message.",
          "minItems": 1,
          "items": {
            "type": "object",
            "properties": {
              "label": { "type": "string", "enum": ["Positive", "Neutral", "Negative", "VeryNegative"] },
              "score": { "type": "number", "description": "-1 (very negative) to 1 (very positive)" }
            },
            "required": ["label", "score"],
            "additionalProperties": false
          }
        },
        "nextBestActions": {
          "type": "array",
          "minItems": 1,
          "maxItems": 3,
          "items": {
            "type": "object",
            "properties": {
              "type": {
                "type": "string",
                "enum": [
                  "RequestDocument", "EscalateToOfficer", "EscalateToSupervisor", "SendStatusUpdate",
                  "OfferCallback", "ShareHelpArticle", "ResolveTicket", "ApologizeAndCompensate"
                ]
              },
              "rationale": { "type": "string" }
            },
            "required": ["type", "rationale"],
            "additionalProperties": false
          }
        }
      },
      "required": ["summary", "overallSentiment", "urgency", "sentimentTrend", "nextBestActions"],
      "additionalProperties": false
    }
    """;

    public const string ReplyName = "suggested_reply";

    public const string Reply = """
    {
      "type": "object",
      "properties": {
        "draft": { "type": "string", "description": "The reply, ready for the agent to edit and send." },
        "usedFacts": {
          "type": "array",
          "description": "Which facts from the context pack this draft relied on.",
          "items": { "type": "string" }
        }
      },
      "required": ["draft", "usedFacts"],
      "additionalProperties": false
    }
    """;
}
