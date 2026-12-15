using Microsoft.AspNetCore.Http;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Admin;

public sealed class AuditLogger(AppDbContext dbContext, IHttpContextAccessor httpContextAccessor, IClock clock) : IAuditLogger
{
    public async Task LogAsync(Guid? actorUserId, string? actorEmail, string action, string? details, CancellationToken cancellationToken)
    {
        var ipAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var entry = new AuditLogEntry(actorUserId, actorEmail, action, details, ipAddress, clock.UtcNow);
        dbContext.AuditLogEntries.Add(entry);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
