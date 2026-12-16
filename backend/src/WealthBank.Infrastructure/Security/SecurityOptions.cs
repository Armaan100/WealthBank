namespace WealthBank.Infrastructure.Security;

/// <summary>Secrets that exist purely for data-at-rest protection - kept separate from Jwt's signing key (least-privilege: a leaked JWT key shouldn't also expose how gov IDs are hashed).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string GovIdHashKey { get; set; } = string.Empty;

    /// <summary>
    /// AWS only (see explain/02, Phase 8). CloudFront attaches this as the
    /// X-Origin-Verify header on every request it forwards to EC2 - proves
    /// the request came through OUR distribution, not just any CloudFront
    /// traffic (the security group's prefix list allows ALL of CloudFront).
    /// Empty locally, where there is no CloudFront in front of the app.
    /// </summary>
    public string? OriginVerifySecret { get; set; }
}
