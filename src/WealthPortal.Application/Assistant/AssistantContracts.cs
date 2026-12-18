using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Assistant;

/// <summary>Everything an assistant is allowed to know about a ticket. Already redacted.</summary>
public sealed record TicketContext(
    string Subject, TicketCategory Category, IReadOnlyList<ContextMessage> Messages,
    ContextApplication? Application, ReplyTone Tone);

public sealed record ContextMessage(MessageAuthor Author, string Body, DateTimeOffset SentAt);

public sealed record ContextApplication(
    string ReferenceNumber, string ProductName, ApplicationStatus Status, IReadOnlyList<string> OutstandingDocuments);

public sealed record TicketInsight(
    string Summary, IReadOnlyList<string> KeyPoints, Sentiment Sentiment, decimal SentimentScore,
    string SentimentReason, string SuggestedResponse, IReadOnlyList<NextBestAction> NextActions);

public sealed record AssistantResult(TicketInsight Insight, string Provider, bool IsFallback);

/// <summary>Implemented by the local rule engine, Claude on Amazon Bedrock and Gemini.</summary>
public interface ITicketAssistant
{
    /// <summary>Part of the cache key, so changing provider produces fresh analyses.</summary>
    string Name { get; }

    Task<AssistantResult> AnalyzeAsync(TicketContext context, CancellationToken ct);
}

public static class AssistantPlaceholders
{
    /// <summary>The model writes this instead of a name; the real name is filled in afterwards and never sent out.</summary>
    public const string CustomerName = "{{customer_name}}";
}
