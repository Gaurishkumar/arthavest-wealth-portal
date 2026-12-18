using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WealthPortal.Domain.Operations;
using WealthPortal.Infrastructure.Messaging;
using static WealthPortal.IntegrationTests.ApiClient;

namespace WealthPortal.IntegrationTests;

[Collection(PortalCollection.Name)]
public class SupportTests(PortalFixture portal)
{
    private static async Task<Guid> OpenTicketAsync(ApiClient customer, string description, Guid? applicationId = null) =>
        (await Expect(HttpStatusCode.Created, customer.PostAsync("tickets",
            new { subject = "Where is my application", category = "Application", description, applicationId }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task Ticket_is_analysed_in_the_background_and_shows_sentiment_in_the_queue()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await OpenTicketAsync(customer, "I am extremely angry, this is the worst service and still no update!!");
        await DrainAsync();

        var agent = await portal.AgentAsync();
        var queue = await agent.GetOkAsync("support/tickets?pageSize=100");
        var row = queue.GetProperty("items").EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == id);
        Assert.Equal("VeryNegative", row.GetProperty("sentiment").GetString());
        Assert.Equal("Test Person", row.GetProperty("customerName").GetString());
    }

    [Fact]
    public async Task Analysis_returns_all_four_ai_outputs_and_is_cached_until_the_conversation_changes()
    {
        var customer = await portal.NewCustomerAsync();
        var applicationId = await customer.SubmittedApplicationAsync();
        var id = await OpenTicketAsync(customer, "Still waiting for an update. My PAN is ABCDE1234F, call 9876543210.", applicationId);
        var agent = await portal.AgentAsync();

        var first = await AnalyzeAsync(agent, id);
        Assert.NotEmpty(first.GetProperty("summary").GetString()!);
        Assert.NotEmpty(first.GetProperty("suggestedResponse").GetString()!);
        Assert.NotEmpty(first.GetProperty("sentiment").GetString()!);
        Assert.True(first.GetProperty("nextActions").GetArrayLength() > 0);
        Assert.Contains("Dear Test,", first.GetProperty("suggestedResponse").GetString());       // name filled in afterwards
        Assert.DoesNotContain("ABCDE1234F", first.GetRawText());                                  // identifiers never reach the assistant
        Assert.DoesNotContain("9876543210", first.GetRawText());

        Assert.Equal(first.GetProperty("id").GetGuid(), (await AnalyzeAsync(agent, id)).GetProperty("id").GetGuid());
        Assert.NotEqual(first.GetProperty("id").GetGuid(), (await AnalyzeAsync(agent, id, regenerate: true)).GetProperty("id").GetGuid());
        Assert.NotEqual(first.GetProperty("id").GetGuid(), (await AnalyzeAsync(agent, id, tone: "Empathetic")).GetProperty("id").GetGuid());

        await Expect(HttpStatusCode.OK, customer.PostAsync($"tickets/{id}/messages", new { body = "Any news?" }));
        var detail = await agent.GetOkAsync($"support/tickets/{id}");
        Assert.True(detail.GetProperty("latestAnalysis").GetProperty("analyzedThrough").GetDateTimeOffset()
            < detail.GetProperty("messages").EnumerateArray().Last().GetProperty("sentAt").GetDateTimeOffset());
        Assert.NotEqual(first.GetProperty("id").GetGuid(), (await AnalyzeAsync(agent, id)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_renamed_customer_is_greeted_and_hidden_from_the_assistant_by_the_new_name()
    {
        var customer = await portal.NewCustomerAsync();
        await Expect(HttpStatusCode.OK, customer.PutAsync("profile", Profile(pan: "", fullName: "Zenobia Quill")));
        var id = await OpenTicketAsync(customer, "This is Zenobia Quill. Still waiting for an update.");

        var analysis = await AnalyzeAsync(await portal.AgentAsync(), id);
        Assert.Contains("Dear Zenobia,", analysis.GetProperty("suggestedResponse").GetString());
        Assert.DoesNotContain("Quill", analysis.GetRawText());
    }

    [Fact]
    public async Task Agent_works_a_ticket_to_resolution_and_internal_notes_stay_internal()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await OpenTicketAsync(customer, "Please help me with my account setup.");
        var agent = await portal.AgentAsync();

        await Expect(HttpStatusCode.OK, agent.PostAsync($"support/tickets/{id}/assign"));
        await Expect(HttpStatusCode.OK, agent.PutAsync($"support/tickets/{id}/priority", new { priority = "High" }));
        var seen1 = await LastCustomerMessageAsync(agent, id);
        await ExpectError(HttpStatusCode.UnprocessableEntity, "reply_required", agent.PostAsync($"support/tickets/{id}/resolve", new { lastCustomerMessageId = seen1 }));
        await Expect(HttpStatusCode.OK, agent.PostAsync($"support/tickets/{id}/messages", new { body = "SECRET-NOTE", isInternal = true, analysisId = (Guid?)null, lastCustomerMessageId = seen1 }));

        var analysis = await AnalyzeAsync(agent, id);
        Assert.DoesNotContain("SECRET-NOTE", analysis.GetRawText());
        var reply = analysis.GetProperty("suggestedResponse").GetString();
        var detail = await Expect(HttpStatusCode.OK, agent.PostAsync($"support/tickets/{id}/messages",
            new { body = reply, isInternal = false, analysisId = analysis.GetProperty("id").GetGuid(), lastCustomerMessageId = seen1 }));
        Assert.Equal("SentUnchanged", detail.GetProperty("latestAnalysis").GetProperty("outcome").GetString());
        Assert.Equal("AwaitingCustomer", detail.GetProperty("status").GetString());

        var seen = await customer.GetOkAsync($"tickets/{id}");
        Assert.DoesNotContain("SECRET-NOTE", seen.GetRawText());
        Assert.DoesNotContain("Sam Dsouza", seen.GetRawText());
        Assert.Equal(2, seen.GetProperty("messages").GetArrayLength());

        // "Dear Test" is now part of the conversation; the customer's name must still not reach the assistant.
        var second = await AnalyzeAsync(agent, id, regenerate: true);
        Assert.DoesNotContain("Person", second.GetRawText());

        await Expect(HttpStatusCode.OK, agent.PostAsync($"support/tickets/{id}/resolve", new { lastCustomerMessageId = seen1 }));
        var types = (await customer.GetOkAsync("notifications")).GetProperty("items").EnumerateArray().Select(n => n.GetProperty("type").GetString()).ToList();
        Assert.Contains("TicketReply", types);
        Assert.Contains("TicketResolved", types);

        await Expect(HttpStatusCode.OK, customer.PostAsync($"tickets/{id}/close"));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "ticket_closed", customer.PostAsync($"tickets/{id}/messages", new { body = "One more" }));
    }

    [Fact]
    public async Task An_analysis_of_another_ticket_cannot_be_attached_to_a_reply()
    {
        var customer = await portal.NewCustomerAsync();
        var one = await OpenTicketAsync(customer, "First question about things");
        var two = await OpenTicketAsync(customer, "Second question about things");
        var agent = await portal.AgentAsync();
        var analysis = await AnalyzeAsync(agent, one);
        await Expect(HttpStatusCode.NotFound, agent.PostAsync($"support/tickets/{two}/messages",
            new { body = "hello", isInternal = false, analysisId = analysis.GetProperty("id").GetGuid(), lastCustomerMessageId = await LastCustomerMessageAsync(agent, two) }));
    }

    [Fact]
    public async Task Agent_cannot_answer_past_a_message_they_have_not_seen()
    {
        var customer = await portal.NewCustomerAsync();
        var id = await OpenTicketAsync(customer, "Please help me with this question.");
        var agent = await portal.AgentAsync();
        var seen = await LastCustomerMessageAsync(agent, id);
        await Expect(HttpStatusCode.OK, customer.PostAsync($"tickets/{id}/messages", new { body = "Wait, there is more" }));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "ticket_changed", agent.PostAsync($"support/tickets/{id}/messages",
            new { body = "Answer", isInternal = false, analysisId = (Guid?)null, lastCustomerMessageId = seen }));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "ticket_changed",
            agent.PostAsync($"support/tickets/{id}/resolve", new { lastCustomerMessageId = seen }));
    }

    [Fact]
    public async Task Many_quick_messages_queue_one_analysis_and_emails_go_first()
    {
        await DrainAsync();
        var customer = await portal.NewCustomerAsync();
        var id = await OpenTicketAsync(customer, "First message of several");
        for (var i = 0; i < 4; i++)
            await Expect(HttpStatusCode.OK, customer.PostAsync($"tickets/{id}/messages", new { body = $"Another thought {i}" }));
        await customer.SubmittedApplicationAsync(); // queues an email after the analysis

        var pending = await portal.WithDbAsync(db => db.OutboxMessages.Where(m => m.Status == OutboxStatus.Pending && m.Attempts == 0).ToListAsync());
        Assert.Single(pending, m => m.Type == "analyze-ticket");
        await portal.Services.GetRequiredService<OutboxProcessor>().ProcessNextAsync(CancellationToken.None);
        var done = await portal.WithDbAsync(db => db.OutboxMessages.Where(m => pending.Select(p => p.Id).Contains(m.Id) && m.Status == OutboxStatus.Processed).ToListAsync());
        Assert.Equal("send-email", Assert.Single(done).Type);
        await DrainAsync();
    }

    [Fact]
    public async Task Outbox_failure_is_retried_later_and_does_not_block_others()
    {
        var bad = await portal.WithDbAsync(async db =>
        {
            var m = OutboxMessage.Create("no-such-handler", "{}", DateTimeOffset.UtcNow);
            db.OutboxMessages.Add(m);
            await db.SaveChangesAsync();
            return m.Id;
        });
        await DrainAsync();
        var stored = await portal.WithDbAsync(db => db.OutboxMessages.SingleAsync(m => m.Id == bad));
        Assert.Equal(1, stored.Attempts);
        Assert.Equal(OutboxStatus.Pending, stored.Status);
        Assert.True(stored.AvailableAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Parallel_workers_never_take_the_same_message()
    {
        await DrainAsync();
        await portal.WithDbAsync(async db =>
        {
            for (var i = 0; i < 30; i++)
                db.OutboxMessages.Add(OutboxMessage.Create("send-email", JsonSerializer.Serialize(new { UserId = Guid.NewGuid(), Subject = "s", Body = "b" }), DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });
        var counts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DrainAsync()));
        Assert.Equal(30, counts.Sum()); // every message handled exactly once
    }

    [Fact]
    public async Task Admin_dashboard_counts()
    {
        var dashboard = await (await portal.AdminAsync()).GetOkAsync("admin/dashboard");
        Assert.True(dashboard.GetProperty("customers").GetInt32() >= 1);
        Assert.Equal(7, dashboard.GetProperty("applicationsByStatus").GetArrayLength());
    }

    private async Task<int> DrainAsync()
    {
        var processor = portal.Services.GetRequiredService<OutboxProcessor>();
        var count = 0;
        while (await processor.ProcessNextAsync(CancellationToken.None)) count++;
        return count;
    }

    private static async Task<Guid> LastCustomerMessageAsync(ApiClient agent, Guid id) =>
        (await agent.GetOkAsync($"support/tickets/{id}")).GetProperty("messages").EnumerateArray()
            .Last(m => m.GetProperty("author").GetString() == "Customer").GetProperty("id").GetGuid();

    private static Task<JsonElement> AnalyzeAsync(ApiClient agent, Guid id, string tone = "Professional", bool regenerate = false) =>
        Expect(HttpStatusCode.OK, agent.PostAsync($"support/tickets/{id}/analysis", new { tone, regenerate }));
}
