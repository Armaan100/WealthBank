using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace WealthBank.Infrastructure.Notifications;

/// <summary>
/// NOTIF-03: real-time push of new notifications to connected clients.
/// Every connection joins a group named after its own user id, so
/// NotificationService can push to "this one user" without the hub needing
/// to track any connection-to-user mapping itself - SignalR's own group
/// membership does that.
/// </summary>
[Authorize]
public sealed class NotificationsHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub");
        if (userId is not null)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, userId);
        }

        await base.OnConnectedAsync();
    }
}
