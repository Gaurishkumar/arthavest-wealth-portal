using System.Text.RegularExpressions;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Assistant;

/// <summary>
/// Deterministic assistant: keyword lists, templates and rules. No network, no cost.
/// Used when no AI provider is configured, and as the fallback when the provider fails.
/// It is honest about its limits: good at routing and tone, shallow on meaning.
/// </summary>
public sealed partial class RuleBasedTicketAssistant : ITicketAssistant
{
    public const string ProviderName = "Local rule engine";

    public string Name => ProviderName;

    public Task<AssistantResult> AnalyzeAsync(TicketContext context, CancellationToken ct)
    {
        var customerTexts = context.Messages
            .Where(m => m.Author == MessageAuthor.Customer)
            .OrderBy(m => m.SentAt)
            .Select(m => m.Body).ToList();
        var latest = customerTexts.LastOrDefault() ?? context.Subject;
        var everything = string.Join(" ", customerTexts.Prepend(context.Subject)).ToLowerInvariant();

        var intents = DetectIntents(everything, context.Category);
        var (sentiment, score, reason) = ScoreSentiment(latest, customerTexts.Count, context);

        var insight = new TicketInsight(
            Summarize(context, customerTexts, latest),
            KeyPoints(context, everything, intents),
            sentiment, score, reason,
            DraftReply(context, intents, sentiment),
            NextActions(context, intents, sentiment));
        return Task.FromResult(new AssistantResult(insight, ProviderName, IsFallback: false));
    }

    // ---------- Intent detection ----------

    [Flags]
    internal enum Intent { None = 0, Fraud = 1, Escalation = 2, Delay = 4, Documents = 8, Technical = 16, Callback = 32, Thanks = 64, Rejection = 128 }

    private static readonly (Intent Intent, string[] Phrases)[] IntentPhrases =
    [
        (Intent.Fraud, ["unauthorised", "unauthorized", "fraud", "hacked", "stolen", "scam", "phishing", "did not make this", "didn't make this", "suspicious"]),
        (Intent.Escalation, ["formal complaint", "ombudsman", "legal action", "lawyer", "consumer court", "rbi", "escalate", "supervisor", "manager"]),
        (Intent.Delay, ["still waiting", "waiting for", "no update", "no response", "pending", "delay", "delayed", "how long", "weeks", "status of"]),
        (Intent.Documents, ["document", "kyc", "upload", "proof", "photograph", "re-upload"]),
        (Intent.Technical, ["error", "not working", "can't log", "cannot log", "unable to log", "login", "crash", "bug", "page", "otp"]),
        (Intent.Callback, ["call me", "call back", "callback", "phone call", "speak to someone", "talk to someone"]),
        (Intent.Thanks, ["thank you", "thanks", "resolved now", "works now", "sorted"]),
        (Intent.Rejection, ["rejected", "declined", "not approved", "refused", "turned down"]),
    ];

    private static Intent DetectIntents(string text, TicketCategory category)
    {
        var found = Intent.None;
        foreach (var (intent, phrases) in IntentPhrases)
            if (phrases.Any(p => ContainsWord(text, p))) found |= intent;
        if (category == TicketCategory.KycDocuments) found |= Intent.Documents;
        if (category == TicketCategory.Technical) found |= Intent.Technical;
        return found;
    }

    /// <summary>Matches at a word start, so "rbi" does not match inside "orbit" but "document" matches "documents".</summary>
    private static bool ContainsWord(string text, string phrase)
    {
        var index = 0;
        while ((index = text.IndexOf(phrase, index, StringComparison.Ordinal)) >= 0)
        {
            if (index == 0 || !char.IsLetterOrDigit(text[index - 1])) return true;
            index++;
        }
        return false;
    }

    // ---------- Sentiment ----------

    private static readonly Dictionary<string, int> Lexicon = new(StringComparer.Ordinal)
    {
        ["thank"] = 2, ["thanks"] = 2, ["great"] = 2, ["good"] = 1, ["excellent"] = 3, ["happy"] = 2, ["helpful"] = 2,
        ["appreciate"] = 2, ["perfect"] = 3, ["resolved"] = 1, ["pleased"] = 2, ["love"] = 2, ["quick"] = 1, ["smooth"] = 1,
        ["bad"] = -2, ["poor"] = -2, ["slow"] = -1, ["delay"] = -1, ["delayed"] = -2, ["waiting"] = -1, ["problem"] = -1,
        ["issue"] = -1, ["error"] = -1, ["confused"] = -1, ["confusing"] = -1, ["worried"] = -2, ["concerned"] = -1,
        ["disappointed"] = -2, ["frustrated"] = -3, ["frustrating"] = -3, ["annoyed"] = -2, ["upset"] = -2, ["angry"] = -3,
        ["unhappy"] = -2, ["terrible"] = -3, ["horrible"] = -3, ["worst"] = -3, ["useless"] = -3, ["ridiculous"] = -3,
        ["unacceptable"] = -3, ["pathetic"] = -3, ["disgusting"] = -3, ["fraud"] = -3, ["scam"] = -3, ["stolen"] = -3,
        ["cheated"] = -3, ["complaint"] = -2, ["rejected"] = -1, ["failed"] = -1, ["nobody"] = -1, ["ignored"] = -2,
        ["urgent"] = -1, ["immediately"] = -1, ["never"] = -1,
    };

    private static readonly HashSet<string> Negators = ["not", "no", "never", "isn't", "wasn't", "don't", "didn't", "can't", "cannot", "hardly"];
    private static readonly HashSet<string> Intensifiers = ["very", "extremely", "really", "so", "totally", "absolutely", "completely"];

    private static (Sentiment, decimal, string) ScoreSentiment(string text, int customerMessages, TicketContext context)
    {
        var words = WordPattern().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();
        var total = 0m;
        var evidence = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            if (!Lexicon.TryGetValue(words[i], out var weight)) continue;
            decimal value = weight;
            if (i > 0 && Intensifiers.Contains(words[i - 1])) value *= 1.5m;
            // "not happy" flips; look back two words for "not very happy".
            if ((i > 0 && Negators.Contains(words[i - 1])) || (i > 1 && Negators.Contains(words[i - 2])))
                value *= -0.8m;
            total += value;
            evidence.Add(words[i]);
        }

        if (text.Count(c => c == '!') >= 2) total -= 1;
        // Shouting: several words written in capitals.
        if (CapsPattern().Count(text) >= 3) total -= 1.5m;
        // Having to write repeatedly without an agent answer is itself a signal.
        if (customerMessages >= 3 && !context.Messages.Any(m => m.Author == MessageAuthor.Agent)) total -= 1;

        var score = Math.Round(total / (Math.Abs(total) + 4m), 2); // squashes any total into -1..1
        var sentiment = score switch
        {
            >= 0.25m => Sentiment.Positive,
            > -0.2m => Sentiment.Neutral,
            > -0.6m => Sentiment.Negative,
            _ => Sentiment.VeryNegative,
        };
        var why = evidence.Count == 0
            ? "No strongly emotional wording in the latest message."
            : $"Wording in the latest message: {string.Join(", ", evidence.Distinct().Take(5))}.";
        return (sentiment, score, why);
    }

    // ---------- Summary ----------

    private static string Summarize(TicketContext context, List<string> customerTexts, string latest)
    {
        var first = customerTexts.FirstOrDefault() ?? context.Subject;
        var parts = new List<string> { $"{context.Subject.TrimEnd('.')}: {FirstSentences(first, 2)}" };
        if (customerTexts.Count > 1)
            parts.Add($"Latest message: {FirstSentences(latest, 1)}");
        if (context.Application is { } app)
            parts.Add($"Linked application {app.ReferenceNumber} ({app.ProductName}) is {Spell(app.Status)}.");
        return string.Join(" ", parts);
    }

    private static string FirstSentences(string text, int count)
    {
        var flat = WhitespacePattern().Replace(text, " ").Trim();
        var sentences = SentencePattern().Split(flat).Where(s => s.Length > 0).Take(count);
        var result = string.Join(" ", sentences);
        return result.Length <= 280 ? result : result[..277] + "...";
    }

    private static List<string> KeyPoints(TicketContext context, string text, Intent intents)
    {
        var points = new List<string> { $"Category: {context.Category}" };
        if (intents.HasFlag(Intent.Fraud)) points.Add("Mentions possible fraud or unauthorised activity");
        if (intents.HasFlag(Intent.Escalation)) points.Add("Mentions escalation, complaint or legal action");
        if (intents.HasFlag(Intent.Rejection)) points.Add("Refers to a rejection or decline");
        if (intents.HasFlag(Intent.Delay)) points.Add("Waiting for an update");
        if (intents.HasFlag(Intent.Documents)) points.Add("Concerns KYC documents");
        if (intents.HasFlag(Intent.Technical)) points.Add("Reports a technical problem");
        if (intents.HasFlag(Intent.Callback)) points.Add("Asks for a call back");
        if (AmountPattern().Match(string.Join(" ", context.Messages.Select(m => m.Body))) is { Success: true } amount) points.Add($"Amount mentioned: {amount.Value.Trim()}");
        if (context.Application is { OutstandingDocuments.Count: > 0 } app)
            points.Add($"Outstanding documents: {string.Join(", ", app.OutstandingDocuments)}");
        return points;
    }

    // ---------- Suggested reply ----------

    private static string DraftReply(TicketContext context, Intent intents, Sentiment sentiment)
    {
        var upset = sentiment is Sentiment.Negative or Sentiment.VeryNegative;
        var opening = context.Tone switch
        {
            ReplyTone.Concise => "Thank you for contacting us.",
            ReplyTone.Empathetic when upset => "I am sorry for the trouble this has caused you. I understand how frustrating it must be, and I want to help put it right.",
            ReplyTone.Empathetic => "Thank you for reaching out. I am glad to help you with this.",
            _ when upset => "I apologise for the inconvenience, and thank you for bringing this to our attention.",
            _ => "Thank you for contacting Arthavest support.",
        };

        var body = Body(context, intents);
        var closing = context.Tone == ReplyTone.Concise
            ? "Reply here if you need anything else."
            : "Please reply to this ticket if you have any further questions.";
        return $"Dear {AssistantPlaceholders.CustomerName},\n\n{opening}\n\n{body}\n\n{closing}\n\nRegards,\nArthavest Support";
    }

    private static string Body(TicketContext context, Intent intents)
    {
        // Most serious first: a fraud report must not get the "here is your status" reply.
        if (intents.HasFlag(Intent.Fraud))
            return "We are treating your report as a priority and passing it to our fraud team. Please change your password now, and do not share any OTP, PIN or password with anyone, including people claiming to be from the bank.";
        if (intents.HasFlag(Intent.Thanks) && !intents.HasFlag(Intent.Delay) && !intents.HasFlag(Intent.Escalation))
            return "I am glad to hear this. If everything is in order, we will mark this ticket as resolved.";
        if (context.Application is { } app)
        {
            var status = app.Status switch
            {
                ApplicationStatus.Draft => $"your application {app.ReferenceNumber} for {app.ProductName} is saved as a draft and has not been submitted yet",
                ApplicationStatus.Submitted => $"your application {app.ReferenceNumber} for {app.ProductName} has been received and is in the queue for an officer",
                ApplicationStatus.UnderReview => $"your application {app.ReferenceNumber} for {app.ProductName} is being reviewed by an officer",
                ApplicationStatus.InfoRequired => $"your application {app.ReferenceNumber} for {app.ProductName} is waiting for information from you",
                ApplicationStatus.Approved => $"your application {app.ReferenceNumber} for {app.ProductName} has been approved",
                ApplicationStatus.Rejected => $"your application {app.ReferenceNumber} for {app.ProductName} was not approved, and the reason is shown on the application page",
                _ => $"your application {app.ReferenceNumber} for {app.ProductName} was withdrawn",
            };
            var docs = app.OutstandingDocuments.Count > 0
                ? $" We still need these documents from you: {string.Join(", ", app.OutstandingDocuments)}. You can upload them on the Documents page."
                : "";
            return $"I have checked, and {status}.{docs} You can follow every step on the application page.";
        }
        if (intents.HasFlag(Intent.Documents))
            return "You can upload or replace KYC documents on the Documents page as a PDF, PNG or JPEG of up to 5 MB. Please check that the whole page is visible and the text is readable.";
        if (intents.HasFlag(Intent.Technical))
            return "Please tell us the steps you took, the time it happened and the exact error message, so our technical team can investigate. Signing out and back in sometimes helps in the meantime.";
        if (intents.HasFlag(Intent.Escalation))
            return "I have noted your concern and will share it with my supervisor for review.";
        return "I am looking into this for you. So that I can help faster, please share any reference number or further details related to your request.";
    }

    // ---------- Next best actions ----------

    private static List<NextBestAction> NextActions(TicketContext context, Intent intents, Sentiment sentiment)
    {
        var actions = new List<NextBestAction>();
        void Add(NextActionType type, string title, string reason) => actions.Add(new NextBestAction(type, title, reason));

        if (intents.HasFlag(Intent.Fraud))
        {
            Add(NextActionType.EscalateToFraudTeam, "Escalate to the fraud team now", "The customer mentions possible fraud or unauthorised activity.");
            Add(NextActionType.RaisePriority, "Set priority to Urgent", "Possible fraud is time-critical.");
        }
        if (intents.HasFlag(Intent.Escalation) || sentiment == Sentiment.VeryNegative)
            Add(NextActionType.EscalateToSupervisor, "Inform a supervisor", "Strong dissatisfaction or a formal complaint is mentioned.");
        if (!intents.HasFlag(Intent.Fraud) && sentiment is Sentiment.Negative or Sentiment.VeryNegative)
            Add(NextActionType.RaisePriority, "Raise the priority", "The customer is unhappy; a fast answer limits the damage.");
        if (context.Application is { Status: ApplicationStatus.Submitted or ApplicationStatus.UnderReview } || (intents.HasFlag(Intent.Delay) && context.Application is null))
            Add(NextActionType.CheckApplicationStatus, "Check the application status", "The customer is waiting for progress.");
        if (intents.HasFlag(Intent.Documents) || context.Application is { OutstandingDocuments.Count: > 0 })
            Add(NextActionType.ReviewKycDocuments, "Ask the KYC team to check the documents", "The issue involves KYC documents.");
        if (intents.HasFlag(Intent.Technical))
            Add(NextActionType.ForwardToTechnicalTeam, "Forward to the technical team", "The customer reports a fault in the portal.");
        if (intents.HasFlag(Intent.Callback))
            Add(NextActionType.ScheduleCallback, "Schedule a call back", "The customer asked to be called.");
        if (intents.HasFlag(Intent.Thanks) && sentiment == Sentiment.Positive)
            Add(NextActionType.ResolveTicket, "Resolve the ticket", "The customer confirms the issue is settled.");
        else
            Add(NextActionType.ReplyToCustomer, "Send the suggested reply", "Keeps the customer informed.");
        if (actions.Count < 2)
            Add(NextActionType.RequestInformation, "Ask for a reference number or details", "The message does not contain enough to act on.");
        return actions.DistinctBy(a => a.Type).Take(5).ToList();
    }

    private static string Spell(ApplicationStatus status) => status switch
    {
        ApplicationStatus.UnderReview => "under review",
        ApplicationStatus.InfoRequired => "waiting for information",
        _ => status.ToString().ToLowerInvariant(),
    };

    [GeneratedRegex(@"[a-z']+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\b[A-Z]{4,}\b")]
    private static partial Regex CapsPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentencePattern();

    [GeneratedRegex(@"(?:₹|\brs\.?|\binr)\s?\d[\d,]*(?:\.\d+)?(?:\s?(?:lakhs?|crores?))?", RegexOptions.IgnoreCase)]
    private static partial Regex AmountPattern();
}
