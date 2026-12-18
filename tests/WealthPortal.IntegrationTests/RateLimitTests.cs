using System.Net;

namespace WealthPortal.IntegrationTests;

public sealed class StrictPortalFixture : PortalFixture
{
    protected override IReadOnlyDictionary<string, string> ExtraSettings =>
        new Dictionary<string, string> { ["RateLimits:AuthPerMinute"] = "3" };
}

public class RateLimitTests(StrictPortalFixture portal) : IClassFixture<StrictPortalFixture>
{
    [Fact]
    public async Task Too_many_login_attempts_give_429()
    {
        var client = portal.NewClient();
        for (var i = 0; i < 3; i++)
            await client.PostAsync("auth/login", new { email = "a@x.test", password = "Wrong#Password1" });
        await ApiClient.ExpectError(HttpStatusCode.TooManyRequests, "rate_limited",
            client.PostAsync("auth/login", new { email = "a@x.test", password = "Wrong#Password1" }));
    }
}
