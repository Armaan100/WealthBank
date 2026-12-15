namespace WealthBank.Application.Abstractions;

/// <summary>
/// Implemented once in Infrastructure as a plain SMTP sender - the same
/// code talks to Mailpit locally (no auth, no TLS) and to SES's SMTP
/// interface in AWS (auth + STARTTLS), because only the connection details
/// change, not the protocol. Application/Domain never know which one is
/// behind this interface - exactly the same pattern as IFileStorage will
/// use for S3/LocalStack later.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken);
}
