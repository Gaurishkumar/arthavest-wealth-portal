namespace WealthPortal.Api.Middleware;

/// <summary>Gives every request an id, returns it to the caller and adds it to every log line of that request.</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        // Always generated here. Accepting a caller's value would let them write into our logs.
        var id = Guid.NewGuid().ToString("N");
        context.Items[ItemKey] = id;
        // The exception handler clears the response, so headers are written at the last moment.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = id;
            return Task.CompletedTask;
        });
        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
            await next(context);
    }
}
