using System.Text.Json;
using WealthBank.Application.Abstractions;
using WealthBank.Infrastructure.AiAssistant;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// The test-only ILlmClient swap docs/02-architecture.md's pipeline diagram
/// calls out ("BedrockLlmClient / FakeLlmClient") - lets AiAssistantController
/// tests run deterministically, with no real network call or token cost,
/// while still exercising the real redaction/schema-validation/caching code
/// around it. Echoes the (already redacted) prompt it received back into
/// the response so a test can assert on what actually reached "the model"
/// without any shared static state.
/// </summary>
public sealed class FakeLlmClient : ILlmClient
{
    public const string FailureTrigger = "AI_SIMULATE_FAILURE";

    public Task<LlmCompletionResult> CompleteStructuredAsync(
        string systemPrompt, string userPrompt, string jsonSchemaName, string jsonSchema, CancellationToken cancellationToken)
    {
        if (userPrompt.Contains(FailureTrigger, StringComparison.Ordinal))
        {
            return Task.FromResult(new LlmCompletionResult(false, null, "fake-model", 0, 0, 1, "Simulated failure."));
        }

        string json = jsonSchemaName == Schemas.InsightsName
            ? JsonSerializer.Serialize(new
            {
                summary = new[] { userPrompt },
                overallSentiment = "Neutral",
                urgency = "Low",
                sentimentTrend = new[] { new { label = "Neutral", score = 0.0 } },
                nextBestActions = new[] { new { type = "ShareHelpArticle", rationale = "Test rationale." } },
            })
            : JsonSerializer.Serialize(new { draft = "Thanks for reaching out - we're looking into this.", usedFacts = new[] { userPrompt } });

        return Task.FromResult(new LlmCompletionResult(true, json, "fake-model", 10, 10, 1, null));
    }
}
