using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Support;
using static WealthPortal.UnitTests.Domain.ProductApplicationTests;
using static WealthPortal.UnitTests.Domain.TestData;

namespace WealthPortal.UnitTests.Domain;

public class TicketTests
{
    private static readonly Guid Agent = Guid.NewGuid();

    private static Ticket NewTicket() =>
        Ticket.Open("TK-1", CustomerId, null, "Where is my card", TicketCategory.Account, "I have not received it.", Now);

    [Fact]
    public void Agent_reply_assigns_the_agent_and_waits_for_the_customer()
    {
        var t = NewTicket();
        t.ReplyAsAgent(Agent, "Checking now", Now);
        Assert.Equal(Agent, t.AssignedAgentId);
        Assert.Equal(TicketStatus.AwaitingCustomer, t.Status);
    }

    [Fact]
    public void Customer_reply_reopens_a_resolved_ticket()
    {
        var t = NewTicket();
        t.ReplyAsAgent(Agent, "Done", Now);
        t.Resolve(Now);
        t.ReplyAsCustomer("Still broken", Now);
        Assert.Equal(TicketStatus.InProgress, t.Status);
        Assert.Null(t.ResolvedAt);
    }

    [Fact]
    public void Internal_note_does_not_change_status_and_does_not_count_as_a_reply()
    {
        var t = NewTicket();
        t.AddInternalNote(Agent, "Suspicious", Now);
        Assert.Equal(TicketStatus.Open, t.Status);
        AssertCode("reply_required", () => t.Resolve(Now));
    }

    [Fact]
    public void Closed_ticket_refuses_everything()
    {
        var t = NewTicket();
        t.Close(Now);
        AssertCode("ticket_closed", () => t.ReplyAsCustomer("Hello", Now));
        AssertCode("ticket_closed", () => t.ReplyAsAgent(Agent, "Hello", Now));
        AssertCode("ticket_closed", () => t.AssignTo(Agent, Now));
    }

    [Fact]
    public void Overtaken_analysis_does_not_change_the_sentiment_shown_in_the_queue()
    {
        TicketAnalysis Analysis(Sentiment s) => TicketAnalysis.Create("h", Now, "s", [], s, 0m, "r", "x", [], ReplyTone.Professional, "p", false, 1, Now);
        var t = NewTicket();
        t.RecordAnalysis(Analysis(Sentiment.Positive), isCurrent: true);
        t.RecordAnalysis(Analysis(Sentiment.VeryNegative), isCurrent: false);
        Assert.Equal(Sentiment.Positive, t.LatestSentiment);
    }

    [Theory]
    [InlineData("Dear Ira,\n\nAll done.", SuggestionOutcome.SentUnchanged)]
    [InlineData("Dear Ira,   All done.", SuggestionOutcome.SentUnchanged)]
    [InlineData("Dear Ira, all finished.", SuggestionOutcome.SentEdited)]
    public void Suggestion_outcome_compares_text_ignoring_whitespace(string sent, SuggestionOutcome expected)
    {
        var a = TicketAnalysis.Create("h", Now, "s", [], Sentiment.Neutral, 5m, "r", "Dear Ira,\n\nAll done.", [],
            ReplyTone.Professional, "p", false, 1, Now);
        a.RecordReply(sent);
        Assert.Equal(expected, a.Outcome);
        Assert.Equal(1m, a.SentimentScore); // clamped
    }

    [Fact]
    public void Outbox_backs_off_and_dead_letters_after_five_attempts()
    {
        var m = OutboxMessage.Create("t", "{}", Now);
        m.MarkFailed("boom", Now);
        Assert.Equal(Now.AddSeconds(30), m.AvailableAt);
        m.MarkFailed("boom", Now);
        Assert.Equal(Now.AddSeconds(60), m.AvailableAt);
        for (var i = 0; i < 3; i++) m.MarkFailed("boom", Now);
        Assert.Equal(OutboxStatus.DeadLettered, m.Status);
    }
}
