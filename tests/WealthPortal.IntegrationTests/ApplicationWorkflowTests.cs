using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WealthPortal.Infrastructure.Messaging;
using static WealthPortal.IntegrationTests.ApiClient;

namespace WealthPortal.IntegrationTests;

[Collection(PortalCollection.Name)]
public class ApplicationWorkflowTests(PortalFixture portal)
{
    [Fact]
    public async Task Full_journey_from_registration_to_approval_and_notification()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await customer.SubmittedApplicationAsync();
        var officer = await portal.OfficerAsync();

        var review = await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/assign"));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "documents_unverified",
            officer.PostAsync($"review/applications/{id}/approve", new { rowVersion = RowVersion(review), note = (string?)null }));

        foreach (var doc in review.GetProperty("application").GetProperty("requiredDocuments").EnumerateArray())
            await Expect(HttpStatusCode.OK, officer.PostAsync($"review/documents/{doc.GetProperty("document").GetProperty("id").GetGuid()}/verify"));

        var approved = await Expect(HttpStatusCode.OK,
            officer.PostAsync($"review/applications/{id}/approve", new { rowVersion = RowVersion(review), note = "All good" }));
        Assert.Equal("Approved", approved.GetProperty("application").GetProperty("status").GetString());

        // The customer sees the status, the timeline and the notifications.
        var seen = await customer.GetOkAsync($"applications/{id}");
        Assert.Equal("Approved", seen.GetProperty("status").GetString());
        Assert.Equal(["Draft", "Submitted", "UnderReview", "Approved"],
            seen.GetProperty("timeline").EnumerateArray().Select(t => t.GetProperty("to").GetString()!));
        Assert.DoesNotContain("Kabir", seen.GetRawText()); // staff names stay internal

        var types = (await customer.GetOkAsync("notifications?pageSize=50")).GetProperty("items").EnumerateArray()
            .Select(n => n.GetProperty("type").GetString()).ToList();
        Assert.Contains("ApplicationApproved", types);
        Assert.Contains("ApplicationSubmitted", types);
        Assert.Equal(2, types.Count(t => t == "DocumentVerified"));

        // The email leaves through the outbox.
        await DrainOutboxAsync();
        var mails = Directory.GetFiles(portal.MailFolder).Select(File.ReadAllText).Where(m => m.Contains(customer.Email)).ToList();
        Assert.Contains(mails, m => m.Contains("approved"));

        // Every step is audited.
        var actions = await portal.WithDbAsync(db => db.AuditEntries.Where(a => a.EntityId == id.ToString()).Select(a => a.Action).ToListAsync());
        Assert.Superset(new HashSet<string> { "application.created", "application.submitted", "application.assigned", "application.approved" }, actions.ToHashSet());
    }

    [Fact]
    public async Task Rejection_reason_reaches_the_customer_and_a_new_application_is_then_possible()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await customer.SubmittedApplicationAsync();
        await ExpectError(HttpStatusCode.Conflict, "application_open", CreateRaw(customer));

        var officer = await portal.OfficerAsync();
        var review = await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/assign"));
        await Expect(HttpStatusCode.BadRequest, officer.PostAsync($"review/applications/{id}/reject", new { rowVersion = RowVersion(review), reason = "" }));
        await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/reject", new { rowVersion = RowVersion(review), reason = "Income documents do not match" }));

        var seen = await customer.GetOkAsync($"applications/{id}");
        Assert.Equal("Income documents do not match", seen.GetProperty("decisionReason").GetString());
        await Expect(HttpStatusCode.Created, CreateRaw(customer));
    }

    [Fact]
    public async Task Information_request_round_trip()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await customer.SubmittedApplicationAsync();
        var officer = await portal.OfficerAsync();
        var review = await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/assign"));
        await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/request-info", new { rowVersion = RowVersion(review), reason = "Please confirm the tenure" }));
        await Expect(HttpStatusCode.OK, customer.PutAsync($"applications/{id}", new { amount = 60_000, tenureMonths = 24, purpose = "Updated" }));
        var resubmitted = await Expect(HttpStatusCode.OK, customer.PostAsync($"applications/{id}/submit"));
        Assert.Equal("Submitted", resubmitted.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Stale_screen_cannot_decide()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await customer.SubmittedApplicationAsync();
        var first = await portal.OfficerAsync();
        var second = await portal.SecondOfficerAsync();
        var old = await Expect(HttpStatusCode.OK, first.PostAsync($"review/applications/{id}/assign"));
        await Expect(HttpStatusCode.OK, second.PostAsync($"review/applications/{id}/assign"));   // takes over
        await Expect(HttpStatusCode.OK, first.PostAsync($"review/applications/{id}/assign"));    // takes it back
        await ExpectError(HttpStatusCode.Conflict, "stale_data",
            first.PostAsync($"review/applications/{id}/reject", new { rowVersion = RowVersion(old), reason = "Based on old data" }));
    }

    [Fact]
    public async Task Parallel_decisions_have_exactly_one_winner()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await customer.SubmittedApplicationAsync();
        var officer = await portal.OfficerAsync();
        var review = await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/assign"));
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            officer.PostAsync($"review/applications/{id}/reject", new { rowVersion = RowVersion(review), reason = "Parallel decision" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        var notes = (await customer.GetOkAsync("notifications?pageSize=50")).GetProperty("items").EnumerateArray()
            .Count(n => n.GetProperty("type").GetString() == "ApplicationRejected");
        Assert.Equal(1, notes);
    }

    [Fact]
    public async Task Parallel_creates_leave_one_open_application()
    {
        var customer = await portal.NewCustomerAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => CreateRaw(customer)));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Cannot_apply_without_profile_or_submit_without_documents()
    {
        var fresh = await portal.NewCustomerAsync(withProfile: false);
        await ExpectError(HttpStatusCode.UnprocessableEntity, "profile_incomplete", CreateRaw(fresh));

        var customer = await portal.NewCustomerAsync();
        var id = (await customer.CreateApplicationAsync()).GetProperty("id").GetGuid();
        await ExpectError(HttpStatusCode.UnprocessableEntity, "documents_missing", customer.PostAsync($"applications/{id}/submit"));
    }

    [Fact]
    public async Task Income_rule_blocks_submission()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        await Expect(HttpStatusCode.OK, customer.PutAsync("profile", Profile(income: 100_000)));
        foreach (var type in new[] { "IdentityProof", "AddressProof", "IncomeProof" })
            await Expect(HttpStatusCode.Created, customer.UploadAsync(type));
        var id = (await customer.CreateApplicationAsync("PL-FLEX", 100_000, 24)).GetProperty("id").GetGuid();
        await ExpectError(HttpStatusCode.UnprocessableEntity, "not_eligible", customer.PostAsync($"applications/{id}/submit"));
    }

    [Fact]
    public async Task Customer_who_is_no_longer_eligible_cannot_be_approved()
    {
        var customer = await portal.NewCustomerAsync();
        foreach (var type in new[] { "IdentityProof", "AddressProof", "IncomeProof" })
            await Expect(HttpStatusCode.Created, customer.UploadAsync(type));
        var id = (await customer.CreateApplicationAsync("PL-FLEX", 100_000, 24)).GetProperty("id").GetGuid();
        await Expect(HttpStatusCode.OK, customer.PostAsync($"applications/{id}/submit"));
        var officer = await portal.OfficerAsync();
        var review = await Expect(HttpStatusCode.OK, officer.PostAsync($"review/applications/{id}/assign"));
        foreach (var doc in review.GetProperty("application").GetProperty("requiredDocuments").EnumerateArray())
            await Expect(HttpStatusCode.OK, officer.PostAsync($"review/documents/{doc.GetProperty("document").GetProperty("id").GetGuid()}/verify"));

        await Expect(HttpStatusCode.OK, customer.PutAsync("profile", Profile(pan: "", income: 1_000)));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "not_eligible",
            officer.PostAsync($"review/applications/{id}/approve", new { rowVersion = RowVersion(review), note = (string?)null }));
    }

    [Theory]
    [InlineData("""{"productId": "00000000-0000-0000-0000-000000000000", "amount": 3000000000, "tenureMonths": null, "purpose": null}""")] // larger than an int
    [InlineData("""{"amount": 50000}""")]                                                                        // productId missing
    [InlineData("""{"productId": "00000000-0000-0000-0000-000000000000", "amount": "abc"}""")]
    [InlineData("""{"productId": "00000000-0000-0000-0000-000000000000", "amount": -5, "tenureMonths": null, "purpose": null}""")]
    public async Task Malformed_input_is_400(string json)
    {
        var customer = await portal.NewCustomerAsync();
        var response = await customer.Http.PostAsync("/api/v1/applications", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task DrainOutboxAsync()
    {
        var processor = portal.Services.GetRequiredService<OutboxProcessor>();
        while (await processor.ProcessNextAsync(CancellationToken.None)) { }
    }

    private static async Task<HttpResponseMessage> CreateRaw(ApiClient customer)
    {
        var product = await customer.ProductAsync("FD-SECURE");
        return await customer.PostAsync("applications",
            new { productId = product.GetProperty("id").GetGuid(), amount = 50_000, tenureMonths = 12, purpose = (string?)null });
    }

    private static string RowVersion(JsonElement review) =>
        review.GetProperty("application").GetProperty("rowVersion").GetString()!;
}
