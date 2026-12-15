namespace WealthBank.Infrastructure.Identity;

/// <summary>
/// Bound from the "Jwt" config section (appsettings.Development.json locally,
/// SSM Parameter Store in AWS - see explain/02). The Options pattern: typed,
/// validated configuration instead of magic strings read ad hoc wherever
/// they're needed.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Symmetric signing key (HMAC-SHA256). Must be at least 32 bytes/256 bits.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "WealthBank";

    public string Audience { get; set; } = "WealthBank.Client";

    /// <summary>AUTH-04: access token lifetime.</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>AUTH-04: refresh token lifetime.</summary>
    public int RefreshTokenDays { get; set; } = 7;
}
