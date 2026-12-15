namespace WealthBank.Infrastructure.AiAssistant;

public sealed class OpenRouterOptions
{
    public const string SectionName = "OpenRouter";

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// "openrouter/free" is OpenRouter's free-models ROUTER, not one fixed
    /// model - it auto-picks a currently-available free model that
    /// supports whatever the request needs (here: structured JSON output),
    /// so the catalog rotating free models in/out doesn't break us.
    /// </summary>
    public string Model { get; set; } = "openrouter/free";

    // Trailing slash is required - HttpClient.BaseAddress + a relative path
    // replaces the base's LAST segment instead of appending to it when
    // there's no trailing slash, which silently turned this into
    // "https://openrouter.ai/api/chat/completions" (dropping "v1") the
    // first time this was wired up.
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1/";

    /// <summary>docs/02-architecture.md §8.2: a slow/hung provider call must never block the agent - 10s and we fall back to "AI unavailable".</summary>
    public int TimeoutSeconds { get; set; } = 10;
}
