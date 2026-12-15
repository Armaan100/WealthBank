namespace WealthBank.Infrastructure.Security;

/// <summary>Secrets that exist purely for data-at-rest protection - kept separate from Jwt's signing key (least-privilege: a leaked JWT key shouldn't also expose how gov IDs are hashed).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string GovIdHashKey { get; set; } = string.Empty;
}
