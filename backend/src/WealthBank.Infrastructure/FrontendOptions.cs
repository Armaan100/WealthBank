namespace WealthBank.Infrastructure;

/// <summary>
/// Bound from the "Frontend" config section - the one place that knows
/// where the SPA is hosted, used only to build links that get emailed to
/// customers (e.g. the verify-email link). Everything else in the API is
/// frontend-agnostic by design; this is the one deliberate exception.
/// </summary>
public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    public string BaseUrl { get; set; } = string.Empty;
}
