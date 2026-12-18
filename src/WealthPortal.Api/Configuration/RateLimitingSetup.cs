using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace WealthPortal.Api.Configuration;

public static class RateLimits
{
    public const string Auth = "auth";
    public const string Refresh = "refresh";
    public const string Ticket = "ticket";
    public const string Upload = "upload";
    public const string Assistant = "assistant";
}

public static class RateLimitingSetup
{
    /// <summary>Counters live in this process. With several instances the effective limit is multiplied (see known limitations).</summary>
    public static IServiceCollection AddPortalRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        int Limit(string name, int fallback) => configuration.GetValue($"RateLimits:{name}PerMinute", fallback);
        var auth = Limit("Auth", 20);
        var refresh = Limit("Refresh", 120);
        var ticket = Limit("Ticket", 10);
        var upload = Limit("Upload", 20);
        var assistant = Limit("Assistant", 20);
        var global = Limit("Global", 300);

        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                await Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Too many requests",
                    detail: "Please wait a minute and try again.",
                    extensions: new Dictionary<string, object?> { ["errorCode"] = "rate_limited" })
                    .ExecuteAsync(context.HttpContext);
            };
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c => Window(UserOrIp(c), global));
            o.AddPolicy(RateLimits.Auth, c => Window("auth:" + Ip(c), auth));
            // Separate from sign-in: an office behind one address refreshes often and must not lock itself out.
            o.AddPolicy(RateLimits.Refresh, c => Window("refresh:" + Ip(c), refresh));
            o.AddPolicy(RateLimits.Ticket, c => Window("ticket:" + UserOrIp(c), ticket));
            o.AddPolicy(RateLimits.Upload, c => Window("upload:" + UserOrIp(c), upload));
            o.AddPolicy(RateLimits.Assistant, c => Window("assistant:" + UserOrIp(c), assistant));
        });
    }

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
        });

    /// <summary>One IPv6 customer usually owns a whole /64 block, so the block is counted, not the address.</summary>
    private static string Ip(HttpContext c)
    {
        var ip = c.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(ip.GetAddressBytes().AsSpan(0, 8))
            : ip.ToString();
    }

    private static string UserOrIp(HttpContext c) => c.User.FindFirst("sub")?.Value ?? Ip(c);
}
