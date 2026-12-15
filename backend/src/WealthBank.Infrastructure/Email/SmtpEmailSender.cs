using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Email;

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var settings = options.Value;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = htmlBody };

        using var client = new SmtpClient
        {
            // Default is 2 minutes - far too long to make a register/resend
            // HTTP request wait on if the mail provider is ever unreachable.
            // A failed send is already non-fatal (see IdentityService's
            // try/catch around this call) - failing fast just means that
            // non-fatal path triggers quickly instead of the caller hanging.
            Timeout = 5_000,
        };

        // Mailpit needs neither - SecureSocketOptions.None, no auth call at
        // all. SES needs StartTls + credentials. One sender class, driven
        // entirely by EmailOptions (see its own doc comment).
        var secureSocketOptions = settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        await client.ConnectAsync(settings.Host, settings.Port, secureSocketOptions, cancellationToken);

        if (!string.IsNullOrEmpty(settings.Username))
        {
            await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
        }

        // MailKit 5.x replaced the simple SendAsync(MimeMessage) overload
        // with a SendRequest wrapper (supports per-send options like
        // envelope sender/recipients override) - the plain constructor
        // here gives the same "just send this message" behaviour as before.
        await client.SendAsync(new SendRequest(message), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
