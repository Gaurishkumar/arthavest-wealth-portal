using Microsoft.AspNetCore.Mvc;
using WealthPortal.Application.Common;
using WealthPortal.Application.Notifications;

namespace WealthPortal.Api.Controllers;

/// <summary>Any signed-in user, through the fallback policy.</summary>
[ApiController, Route("api/v1/notifications")]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    public sealed record UnreadCount(int Count);

    [HttpGet]
    public Task<PagedResult<NotificationDto>> List(
        bool unreadOnly = false, int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        notifications.ListAsync(unreadOnly, page, pageSize, ct);

    [HttpGet("unread-count")]
    public async Task<UnreadCount> Unread(CancellationToken ct) => new(await notifications.CountUnreadAsync(ct));

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        await notifications.MarkAllReadAsync(ct);
        return NoContent();
    }
}
