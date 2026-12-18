using WealthPortal.Application.Assistant;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Support;

namespace WealthPortal.UnitTests.Assistant;

public class RuleBasedTicketAssistantTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private static async Task<TicketInsight> Analyze(
        string body, TicketCategory category = TicketCategory.Other, ContextApplication? app = null,
        ReplyTone tone = ReplyTone.Professional, string subject = "Help")
    {
        var context = new TicketContext(subject, category, [new ContextMessage(MessageAuthor.Customer, body, Now)], app, tone);
        return (await new RuleBasedTicketAssistant().AnalyzeAsync(context, CancellationToken.None)).Insight;
    }

    [Theory]
    [InlineData("Thank you so much, the team was very helpful and quick!", Sentiment.Positive)]
    [InlineData("Please tell me the opening hours of the branch.", Sentiment.Neutral)]
    [InlineData("I am disappointed, there is a delay and nobody answers.", Sentiment.Negative)]
    [InlineData("This is TERRIBLE and RIDICULOUS. Worst bank, completely useless, I am very angry!!", Sentiment.VeryNegative)]
    public async Task Sentiment_follows_the_wording(string text, Sentiment expected) =>
        Assert.Equal(expected, (await Analyze(text)).Sentiment);

    [Fact]
    public async Task Negation_flips_a_positive_word()
    {
        var plain = await Analyze("I am happy with this");
        var negated = await Analyze("I am not happy with this");
        Assert.True(plain.SentimentScore > 0);
        Assert.True(negated.SentimentScore < 0);
    }

    [Fact]
    public async Task Fraud_is_escalated_first_and_reply_gives_safety_advice()
    {
        var r = await Analyze("There is an unauthorised transaction on my account, I think I was hacked");
        Assert.Equal(NextActionType.EscalateToFraudTeam, r.NextActions[0].Type);
        Assert.Contains("fraud team", r.SuggestedResponse);
        Assert.Contains("do not share any OTP", r.SuggestedResponse);
    }

    [Fact]
    public async Task Reply_uses_the_real_application_status_and_outstanding_documents()
    {
        var app = new ContextApplication("AV-2026-000007", "Growth SIP", ApplicationStatus.InfoRequired, ["address proof"]);
        var r = await Analyze("What is the status of my application? Still waiting.", TicketCategory.Application, app);
        Assert.Contains("AV-2026-000007", r.SuggestedResponse);
        Assert.Contains("waiting for information", r.SuggestedResponse);
        Assert.Contains("address proof", r.SuggestedResponse);
        Assert.Contains("AV-2026-000007", r.Summary);
    }

    [Fact]
    public async Task Reply_never_contains_a_real_name()
    {
        var r = await Analyze("hello");
        Assert.Contains(AssistantPlaceholders.CustomerName, r.SuggestedResponse);
    }

    [Fact]
    public async Task Tone_changes_the_reply()
    {
        var text = "I am very frustrated with this delay";
        var replies = new[]
        {
            (await Analyze(text, tone: ReplyTone.Professional)).SuggestedResponse,
            (await Analyze(text, tone: ReplyTone.Empathetic)).SuggestedResponse,
            (await Analyze(text, tone: ReplyTone.Concise)).SuggestedResponse,
        };
        Assert.Equal(3, replies.Distinct().Count());
    }

    [Fact]
    public async Task Happy_customer_leads_to_resolve() =>
        Assert.Contains((await Analyze("Thank you, everything is perfect and works now!")).NextActions, a => a.Type == NextActionType.ResolveTicket);

    [Theory]
    [InlineData("I transferred Rs 50,000 yesterday", "Amount mentioned: Rs 50,000")]
    [InlineData("It took 2 hours 30 minutes", null)]
    public async Task Amounts_are_found_but_not_inside_words(string text, string? expected) =>
        Assert.Equal(expected, (await Analyze(text)).KeyPoints.SingleOrDefault(k => k.StartsWith("Amount")));

    [Fact]
    public async Task Short_words_match_only_at_word_start() =>
        Assert.DoesNotContain((await Analyze("The orbit of the moon is nice")).KeyPoints, k => k.Contains("escalation"));
}
