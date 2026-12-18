using System.ComponentModel.DataAnnotations;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Support;

public sealed record CreateTicketRequest(
    [Required, StringLength(150, MinimumLength = 5)] string Subject,
    TicketCategory Category,
    [Required, StringLength(4000, MinimumLength = 10)] string Description,
    Guid? ApplicationId);

public sealed record TicketReplyRequest([Required, StringLength(4000, MinimumLength = 1)] string Body);

/// <summary>
/// <paramref name="AnalysisId"/> says which AI suggestion this reply started from, if any.
/// <paramref name="LastCustomerMessageId"/> is the newest customer message the agent had on screen.
/// </summary>
public sealed record AgentReplyRequest(
    [Required, StringLength(4000, MinimumLength = 1)] string Body,
    bool IsInternal,
    Guid? AnalysisId,
    Guid LastCustomerMessageId);

public sealed record ResolveTicketRequest(Guid LastCustomerMessageId);

public sealed record SetPriorityRequest(TicketPriority Priority);

public sealed record AnalyzeTicketRequest(ReplyTone Tone, bool Regenerate);

public sealed record TicketListItem(
    Guid Id, string ReferenceNumber, string Subject, TicketCategory Category, TicketStatus Status,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record TicketMessageDto(
    Guid Id, MessageAuthor Author, string AuthorName, string Body, bool IsInternal, DateTimeOffset SentAt);

public sealed record TicketDetail(
    Guid Id, string ReferenceNumber, string Subject, TicketCategory Category, TicketStatus Status,
    Guid? ApplicationId, string? ApplicationReference, DateTimeOffset CreatedAt,
    IReadOnlyList<TicketMessageDto> Messages);

public sealed record AgentTicketListItem(
    Guid Id, string ReferenceNumber, string Subject, TicketCategory Category, TicketStatus Status,
    TicketPriority Priority, Sentiment? Sentiment, Guid CustomerId, string? CustomerName,
    Guid? AssignedAgentId, string? AssignedAgentName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>Only the facts an agent needs. No income, PAN or documents.</summary>
public sealed record LinkedApplication(
    string ReferenceNumber, string ProductName, ApplicationStatus Status, DateTimeOffset? SubmittedAt);

public sealed record AgentTicketDetail(
    Guid Id, string ReferenceNumber, string Subject, TicketCategory Category, TicketStatus Status,
    TicketPriority Priority, Guid CustomerId, string CustomerName, string CustomerEmail,
    Guid? AssignedAgentId, string? AssignedAgentName, LinkedApplication? Application,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    IReadOnlyList<TicketMessageDto> Messages, TicketAnalysisDto? LatestAnalysis);

public sealed record TicketAnalysisDto(
    Guid Id, string Summary, IReadOnlyList<string> KeyPoints, Sentiment Sentiment, decimal SentimentScore,
    string SentimentReason, string SuggestedResponse, IReadOnlyList<NextBestAction> NextActions,
    ReplyTone Tone, string Provider, bool IsFallback, int LatencyMs, SuggestionOutcome Outcome,
    DateTimeOffset CreatedAt, DateTimeOffset AnalyzedThrough)
{
    public static TicketAnalysisDto From(TicketAnalysis a) => new(
        a.Id, a.Summary, a.KeyPoints, a.Sentiment, a.SentimentScore, a.SentimentReason,
        a.SuggestedResponse, a.NextActions, a.Tone, a.Provider, a.IsFallback, a.LatencyMs,
        a.Outcome, a.CreatedAt, a.AnalyzedThrough);
}

public sealed record SupportSummary(int Open, int Mine, int AwaitingCustomer, int Unhappy);
