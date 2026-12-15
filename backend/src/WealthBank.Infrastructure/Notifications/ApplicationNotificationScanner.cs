using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Notifications;

/// <summary>
/// §7's two time-based notifications - "SLA breach (> 48h)" and "Draft
/// expiring in 3 days" - have no HTTP request to trigger them from; they
/// only become true as time passes. This is the periodic scan that notices.
/// A singleton BackgroundService resolving a fresh scope per tick (so it
/// gets its own scoped AppDbContext/NotificationService each time, not one
/// held open for the app's whole lifetime).
/// </summary>
public sealed class ApplicationNotificationScanner(
    IServiceScopeFactory scopeFactory, IClock clock, ILogger<ApplicationNotificationScanner> logger) : BackgroundService
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ScanInterval);
        do
        {
            try
            {
                await ScanOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Application notification scan failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ScanOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var now = clock.UtcNow;

        var candidates = await dbContext.Applications
            .Where(a => a.Status == ApplicationStatus.Draft
                || a.Status == ApplicationStatus.Submitted
                || a.Status == ApplicationStatus.UnderReview)
            .ToListAsync(cancellationToken);

        var products = await dbContext.Products.ToDictionaryAsync(p => p.Code, cancellationToken);
        var changed = false;

        foreach (var application in candidates)
        {
            if (application.NeedsDraftExpiryWarning(now))
            {
                var productName = products.TryGetValue(application.ProductCode, out var product) ? product.Name : application.ProductCode;
                await notificationService.NotifyDraftExpiringSoonAsync(
                    application.CustomerUserId, application.Id, productName, cancellationToken);
                application.MarkDraftExpiryWarned(now);
                changed = true;
            }

            if (application.NeedsSlaBreachNotification(now))
            {
                await notificationService.NotifySlaBreachAsync(
                    application.AssignedOfficerUserId, application.Id, application.ReferenceNumber ?? application.Id.ToString(), cancellationToken);
                application.MarkSlaBreachNotified(now);
                changed = true;
            }
        }

        if (changed)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
