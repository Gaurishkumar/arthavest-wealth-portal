using WealthPortal.Domain.Common;

namespace WealthPortal.Domain.Notifications;

public enum NotificationType
{
    ApplicationSubmitted,
    ApplicationUnderReview,
    ApplicationInfoRequired,
    ApplicationApproved,
    ApplicationRejected,
    DocumentVerified,
    DocumentRejected,
    TicketReply,
    TicketResolved,
}

public sealed class Notification
{
    private Notification() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Title { get; private set; } = "";
    public string Body { get; private set; } = "";

    /// <summary>Route inside the frontend, for example /applications/{id}.</summary>
    public string? Link { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    public static Notification Create(
        Guid userId, NotificationType type, string title, string body, string? link, DateTimeOffset now) => new()
        {
            UserId = userId,
            Type = type,
            Title = Guard.Required(title, "Title", 150),
            Body = Guard.Required(body, "Body", 1000),
            Link = link,
            CreatedAt = now,
        };

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;
}
