namespace WealthBank.Infrastructure.Email;

/// <summary>
/// Bound from the "Email" config section. Locally this points at Mailpit
/// (no auth, no TLS, port 1025). In AWS it points at SES's SMTP endpoint
/// (STARTTLS, port 587, SES SMTP credentials from Parameter Store) - same
/// code, only these values change. See explain/02-aws-deployment-map.md.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 1025;

    public bool UseStartTls { get; set; }

    /// <summary>Empty locally (Mailpit needs no auth); set in AWS (SES SMTP credentials).</summary>
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FromAddress { get; set; } = "noreply@wealthbank.local";

    public string FromName { get; set; } = "WealthBank";
}
