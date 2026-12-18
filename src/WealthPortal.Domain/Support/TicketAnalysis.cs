namespace WealthPortal.Domain.Support;

public enum Sentiment { Positive, Neutral, Negative, VeryNegative }

/// <summary>How the suggested reply should sound.</summary>
public enum ReplyTone { Professional, Empathetic, Concise }

/// <summary>
/// The only actions the assistant may suggest. A closed list means a model can never
/// invent something the bank does not do.
/// </summary>
public enum NextActionType
{
    ReplyToCustomer,
    RequestInformation,
    CheckApplicationStatus,
    ReviewKycDocuments,
    EscalateToSupervisor,
    EscalateToFraudTeam,
    RaisePriority,
    ForwardToTechnicalTeam,
    ScheduleCallback,
    ResolveTicket,
}

/// <summary>What the agent did with a suggested reply. Measures whether the AI actually helps.</summary>
public enum SuggestionOutcome { Pending, SentUnchanged, SentEdited }

public sealed record NextBestAction(NextActionType Type, string Title, string Reason);

/// <summary>One stored AI result for one exact state of a ticket conversation.</summary>
public sealed class TicketAnalysis
{
    private TicketAnalysis() { }

    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }

    /// <summary>SHA-256 of the conversation, tone and prompt version. Same hash means the stored result is reusable.</summary>
    public string InputHash { get; private set; } = "";
    public string Summary { get; private set; } = "";
    public List<string> KeyPoints { get; private set; } = [];
    public Sentiment Sentiment { get; private set; }

    /// <summary>-1 (very negative) to +1 (very positive).</summary>
    public decimal SentimentScore { get; private set; }
    public string SentimentReason { get; private set; } = "";
    public string SuggestedResponse { get; private set; } = "";
    public List<NextBestAction> NextActions { get; private set; } = [];
    public ReplyTone Tone { get; private set; }
    public string Provider { get; private set; } = "";
    public bool IsFallback { get; private set; }
    public int LatencyMs { get; private set; }
    public SuggestionOutcome Outcome { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Time of the newest customer message that was analysed. Anything later makes this result stale.</summary>
    public DateTimeOffset AnalyzedThrough { get; private set; }

    public static TicketAnalysis Create(
        string inputHash, DateTimeOffset analyzedThrough, string summary, IEnumerable<string> keyPoints,
        Sentiment sentiment, decimal sentimentScore, string sentimentReason,
        string suggestedResponse, IEnumerable<NextBestAction> nextActions,
        ReplyTone tone, string provider, bool isFallback, int latencyMs, DateTimeOffset now) => new()
        {
            InputHash = inputHash,
            AnalyzedThrough = analyzedThrough,
            Summary = Clip(summary, 1000),
            KeyPoints = keyPoints.Take(6).Select(k => Clip(k, 300)).ToList(),
            Sentiment = sentiment,
            SentimentScore = Math.Clamp(sentimentScore, -1m, 1m),
            SentimentReason = Clip(sentimentReason, 400),
            SuggestedResponse = Clip(suggestedResponse, 4000),
            NextActions = nextActions.Take(5)
                .Select(a => a with { Title = Clip(a.Title, 120), Reason = Clip(a.Reason, 300) }).ToList(),
            Tone = tone,
            Provider = provider,
            IsFallback = isFallback,
            LatencyMs = latencyMs,
            Outcome = SuggestionOutcome.Pending,
            CreatedAt = now,
        };

    /// <summary>Compares what was sent with what was suggested. Whitespace differences do not count as edits.</summary>
    public void RecordReply(string sentBody)
    {
        Outcome = Normalize(sentBody) == Normalize(SuggestedResponse)
            ? SuggestionOutcome.SentUnchanged
            : SuggestionOutcome.SentEdited;
    }

    private static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
