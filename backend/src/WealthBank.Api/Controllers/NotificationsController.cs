using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;

namespace WealthBank.Api.Controllers;

/// <summary>NOTIF-01: the bell icon. Works identically for a customer or staff member - every role gets its own notification rows.</summary>
[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationService notificationService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMyNotifications(CancellationToken cancellationToken)
    {
        var notifications = await notificationService.GetMyNotificationsAsync(CurrentUserId, cancellationToken);
        return Ok(notifications.Select(n => new
        {
            id = n.Id,
            title = n.Title,
            body = n.Body,
            link = n.Link,
            isRead = n.IsRead,
            createdAtUtc = n.CreatedAtUtc,
        }));
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken)
    {
        var count = await notificationService.GetUnreadCountAsync(CurrentUserId, cancellationToken);
        return Ok(new { count });
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkAsRead(Guid id, CancellationToken cancellationToken)
    {
        var found = await notificationService.MarkAsReadAsync(CurrentUserId, id, cancellationToken);
        if (!found)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Notification not found.");
        }

        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken)
    {
        await notificationService.MarkAllAsReadAsync(CurrentUserId, cancellationToken);
        return NoContent();
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
