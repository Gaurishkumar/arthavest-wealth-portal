using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Operations;
using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Notifications;

public sealed class Notifier(IAppDbContext db, TimeProvider clock) : INotifier
{
    public void Notify(Guid userId, NotificationType type, string title, string body, string? link)
    {
        var now = clock.GetUtcNow();
        db.Notifications.Add(Notification.Create(userId, type, title, body, link, now));
        // Only the user id is queued. The address is looked up when the email is sent.
        db.OutboxMessages.Add(Outbox.Email(new SendEmailPayload(userId, title, body), now));
    }
}
