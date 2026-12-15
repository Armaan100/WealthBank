using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.AiAssistant;

/// <summary>
/// The direct-API ILlmClient implementation, swapped in for the
/// Bedrock-shaped one the design doc describes - see
/// explain/03-ai-assistant-bedrock-design.md. OpenRouter speaks the same
/// OpenAI-style chat-completions shape, including `response_format:
/// json_schema` for AI-07's structured output.
/// </summary>
public sealed class OpenRouterLlmClient : ILlmClient
{
    private readonly HttpClient httpClient;
    private readonly OpenRouterOptions options;
    private readonly ILogger<OpenRouterLlmClient> logger;

    public OpenRouterLlmClient(HttpClient httpClient, IOptions<OpenRouterOptions> options, ILogger<OpenRouterLlmClient> logger)
    {
        this.httpClient = httpClient;
        this.options = options.Value;
        this.logger = logger;

        // Must end in "/" - see OpenRouterOptions.BaseUrl's comment.
        var baseUrl = this.options.BaseUrl.EndsWith('/') ? this.options.BaseUrl : this.options.BaseUrl + "/";
        this.httpClient.BaseAddress = new Uri(baseUrl);
        this.httpClient.Timeout = TimeSpan.FromSeconds(this.options.TimeoutSeconds);
        this.httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", this.options.ApiKey);
    }

    public async Task<LlmCompletionResult> CompleteStructuredAsync(
        string systemPrompt, string userPrompt, string jsonSchemaName, string jsonSchema, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var schemaDocument = JsonDocument.Parse(jsonSchema);

            var requestBody = new
            {
                model = options.Model,
                messages = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt },
                },
                response_format = new
                {
                    type = "json_schema",
                    json_schema = new
                    {
                        name = jsonSchemaName,
                        strict = true,
                        schema = schemaDocument.RootElement,
                    },
                },
            };

            using var response = await httpClient.PostAsync(
                "chat/completions",
                new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json"),
                cancellationToken);

            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OpenRouter call failed with {StatusCode}: {Body}", response.StatusCode, responseText);
                return new LlmCompletionResult(false, null, options.Model, 0, 0, (int)stopwatch.ElapsedMilliseconds, $"Provider returned {(int)response.StatusCode}.");
            }

            using var document = JsonDocument.Parse(responseText);
            var root = document.RootElement;

            var finishReason = root.GetProperty("choices")[0].GetProperty("finish_reason").GetString();
            if (finishReason is "refusal" or "content_filter")
            {
                return new LlmCompletionResult(false, null, options.Model, 0, 0, (int)stopwatch.ElapsedMilliseconds, "The model declined to respond.");
            }

            var content = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(content))
            {
                return new LlmCompletionResult(false, null, options.Model, 0, 0, (int)stopwatch.ElapsedMilliseconds, "Empty response.");
            }

            var actualModel = root.TryGetProperty("model", out var modelProp) ? modelProp.GetString() ?? options.Model : options.Model;
            var inputTokens = root.TryGetProperty("usage", out var usage) && usage.TryGetProperty("prompt_tokens", out var pt) ? pt.GetInt32() : 0;
            var outputTokens = root.TryGetProperty("usage", out usage) && usage.TryGetProperty("completion_tokens", out var ct) ? ct.GetInt32() : 0;

            return new LlmCompletionResult(true, content, actualModel, inputTokens, outputTokens, (int)stopwatch.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException)
        {
            stopwatch.Stop();
            return new LlmCompletionResult(false, null, options.Model, 0, 0, (int)stopwatch.ElapsedMilliseconds, "The AI provider timed out.");
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogWarning(ex, "OpenRouter call threw.");
            return new LlmCompletionResult(false, null, options.Model, 0, 0, (int)stopwatch.ElapsedMilliseconds, "The AI provider is unavailable.");
        }
    }
}
