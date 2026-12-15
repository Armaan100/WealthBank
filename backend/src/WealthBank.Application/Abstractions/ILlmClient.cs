namespace WealthBank.Application.Abstractions;

/// <summary>
/// One abstraction over "call an LLM and get JSON back", so the provider
/// (OpenRouter today, Bedrock or anything else later) never leaks into
/// AiAssistantService - see explain/03-ai-assistant-bedrock-design.md.
/// </summary>
public interface ILlmClient
{
    /// <summary>
    /// AI-07: requests a response constrained to <paramref name="jsonSchema"/>
    /// (a JSON Schema document, as a string). The caller still has to
    /// deserialize and validate the result against real C# records/enums -
    /// this only asks the provider to try; it is not the safety guarantee.
    /// </summary>
    Task<LlmCompletionResult> CompleteStructuredAsync(
        string systemPrompt, string userPrompt, string jsonSchemaName, string jsonSchema, CancellationToken cancellationToken);
}

public sealed record LlmCompletionResult(
    bool Succeeded, string? Json, string Model, int InputTokens, int OutputTokens, int LatencyMs, string? Error);
