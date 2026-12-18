using WealthPortal.Api.Middleware;
using WealthPortal.Application.Abstractions;

namespace WealthPortal.Api.Configuration;

/// <summary>Reads the caller from the validated token. In the background worker there is no HttpContext and no user.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private HttpContext? Context => accessor.HttpContext;

    public Guid? IdOrNull => Guid.TryParse(Context?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public Guid Id => IdOrNull ?? throw new InvalidOperationException("No signed-in user.");

    public string? IpAddress => Context?.Connection.RemoteIpAddress?.ToString();

    public string? CorrelationId => Context?.Items[CorrelationIdMiddleware.ItemKey] as string;
}
