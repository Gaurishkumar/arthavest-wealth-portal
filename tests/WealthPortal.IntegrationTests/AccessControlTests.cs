using System.Net;

namespace WealthPortal.IntegrationTests;

[Collection(PortalCollection.Name)]
public class AccessControlTests(PortalFixture portal)
{
    /// <summary>Role by role, which areas answer 200 and which answer 403.</summary>
    [Theory]
    [InlineData("customer@arthavest.test", "profile,applications,documents,tickets")]
    [InlineData("officer@arthavest.test", "review/applications,review/summary")]
    [InlineData("agent@arthavest.test", "support/tickets,support/summary")]
    [InlineData("admin@arthavest.test", "admin/dashboard,admin/users,admin/audit,admin/products")]
    public async Task Each_role_reaches_only_its_own_area(string email, string allowed)
    {
        string[] everything =
        [
            "profile", "applications", "documents", "tickets", "review/applications", "review/summary",
            "support/tickets", "support/summary", "admin/dashboard", "admin/users", "admin/audit", "admin/products",
        ];
        var mine = allowed.Split(',');
        var client = await portal.SignedInAsync(email);
        foreach (var path in everything)
        {
            var status = (await client.GetAsync(path)).StatusCode;
            Assert.True(status == (mine.Contains(path) ? HttpStatusCode.OK : HttpStatusCode.Forbidden), $"{email} {path}: {status}");
        }
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("applications")]
    [InlineData("notifications")]
    [InlineData("review/applications")]
    [InlineData("support/tickets")]
    [InlineData("admin/audit")]
    public async Task Anonymous_is_401(string path) =>
        await ApiClient.Expect(HttpStatusCode.Unauthorized, portal.NewClient().GetAsync(path));

    [Fact]
    public async Task Other_customers_data_looks_nonexistent()
    {
        var owner = await portal.NewCustomerAsync();
        var applicationId = await owner.SubmittedApplicationAsync();
        var documentId = (await owner.GetOkAsync("documents"))[0].GetProperty("id").GetGuid();
        var ticket = await ApiClient.Expect(HttpStatusCode.Created, owner.PostAsync("tickets",
            new { subject = "Private matter", category = "Other", description = "Something private here", applicationId }));
        var ticketId = ticket.GetProperty("id").GetGuid();

        var stranger = await portal.NewCustomerAsync();
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.GetAsync($"applications/{applicationId}"));
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.PostAsync($"applications/{applicationId}/withdraw"));
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.GetAsync($"documents/{documentId}/content"));
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.GetAsync($"tickets/{ticketId}"));
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.PostAsync($"tickets/{ticketId}/messages", new { body = "hi" }));
        // Linking a ticket to someone else's application must fail too.
        await ApiClient.Expect(HttpStatusCode.NotFound, stranger.PostAsync("tickets",
            new { subject = "Probe attempt", category = "Other", description = "Trying to link it", applicationId }));
    }

    [Fact]
    public async Task Draft_is_invisible_to_officers()
    {
        var customer = await portal.NewCustomerAsync();
        var id = (await customer.CreateApplicationAsync()).GetProperty("id").GetGuid();
        var officer = await portal.OfficerAsync();
        await ApiClient.Expect(HttpStatusCode.NotFound, officer.GetAsync($"review/applications/{id}"));
    }

    [Fact]
    public async Task Unknown_api_path_is_json_404_and_security_headers_are_present()
    {
        var response = await portal.NewClient().GetAsync("nothing/here");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        Assert.NotEmpty(response.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task Health_endpoints_answer()
    {
        var http = portal.NewClient().Http;
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health/ready")).StatusCode);
    }
}
