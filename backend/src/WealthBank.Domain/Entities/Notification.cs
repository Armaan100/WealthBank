namespace WealthBank.Domain.Entities;

/// <summary>
/// NOTIF-01: one row per recipient per event - a KYC rejection notifying
/// both the customer and (separately) nobody else still means exactly one
/// row, but "New KYC submission in queue" notifying 3 officers means THREE
/// rows (one per officer), each independently readable/unreadable. That's
/// what lets the bell icon's unread count be a simple per-user query.
/// </summary>
public sealed class Notification
{
    public Guid Id { get; private set; }

    public Guid RecipientUserId { get; private set; }

    public string Title { get; private set; }

    /// <summary>NOTIF-05 (for the email twin of this notification, built alongside it): never an ID number, never an amount.</summary>
    public string Body { get; private set; }

    /// <summary>Relative frontend path (e.g. "/applications/{id}") the notification should open when clicked. Null for a notification with no obvious destination.</summary>
    public string? Link { get; private set; }

    public bool IsRead { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? ReadAtUtc { get; private set; }

    private Notification()
    {
        Title = string.Empty;
        Body = string.Empty;
    }

    private Notification(Guid id, Guid recipientUserId, string title, string body, string? link, DateTime nowUtc)
    {
        Id = id;
        RecipientUserId = recipientUserId;
        Title = title;
        Body = body;
        Link = link;
        CreatedAtUtc = nowUtc;
    }

    public static Notification Create(Guid recipientUserId, string title, string body, string? link, DateTime nowUtc) =>
        new(Guid.NewGuid(), recipientUserId, title, body, link, nowUtc);

    public void MarkRead(DateTime nowUtc)
    {
        if (IsRead)
        {
            return;
        }

        IsRead = true;
        ReadAtUtc = nowUtc;
    }
}
