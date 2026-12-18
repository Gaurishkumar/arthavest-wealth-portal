using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Notifications;

public sealed record NotificationDto(
    Guid Id, NotificationType Type, string Title, string Body, string? Link, DateTimeOffset CreatedAt, bool IsRead);

public sealed class NotificationService(IAppDbContext db, ICurrentUser user, TimeProvider clock)
{
    public Task<PagedResult<NotificationDto>> ListAsync(bool unreadOnly, int page, int pageSize, CancellationToken ct) =>
        db.Notifications.AsNoTracking()
            .Where(n => n.UserId == user.Id && (!unreadOnly || n.ReadAt == null))
            .OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.Link, n.CreatedAt, n.ReadAt != null))
            .ToPagedAsync(page, pageSize, ct);

    public Task<int> CountUnreadAsync(CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.UserId == user.Id && n.ReadAt == null, ct);

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == user.Id, ct)
            ?? throw new NotFoundException("Notification");
        notification.MarkRead(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }

    /// <summary>One UPDATE statement instead of loading every row.</summary>
    public Task MarkAllReadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Notifications.Where(n => n.UserId == user.Id && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }
}
