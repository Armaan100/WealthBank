using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Notifications;

/// <summary>
/// NOTIF-04's "sent asynchronously... failed sends are retried." Consumes
/// EmailQueue off the request thread entirely, so a slow or unreachable
/// SMTP server never makes a KYC/application action itself slow or
/// failing. 3 attempts with a short growing delay, then gives up and logs -
/// "retried" doesn't mean "retried forever" without a durable queue behind
/// it (see IEmailQueue's doc comment).
/// </summary>
public sealed class EmailDispatcherBackgroundService(
    EmailQueue queue, IServiceScopeFactory scopeFactory, ILogger<EmailDispatcherBackgroundService> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await SendWithRetryAsync(email, stoppingToken);
        }
    }

    private async Task SendWithRetryAsync(QueuedEmail email, CancellationToken stoppingToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                // IEmailSender is scoped (SmtpEmailSender has no scoped
                // dependencies today, but resolving it through a fresh
                // scope per send is what stays correct if that ever changes).
                using var scope = scopeFactory.CreateScope();
                var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                await emailSender.SendAsync(email.ToEmail, email.Subject, email.HtmlBody, stoppingToken);
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts)
            {
                logger.LogWarning(
                    ex, "Failed to send notification email to {Email} (attempt {Attempt}/{MaxAttempts}) - retrying.",
                    email.ToEmail, attempt, MaxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex, "Failed to send notification email to {Email} after {MaxAttempts} attempts - giving up.",
                    email.ToEmail, MaxAttempts);
            }
        }
    }
}
