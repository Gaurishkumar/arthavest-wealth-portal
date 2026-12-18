using WealthPortal.Domain.Common;

namespace WealthPortal.Domain.Support;

public enum TicketCategory { Account, Application, KycDocuments, Payments, Technical, Complaint, Other }

public enum TicketPriority { Low, Normal, High, Urgent }

public enum TicketStatus { Open, InProgress, AwaitingCustomer, Resolved, Closed }

public enum MessageAuthor { Customer, Agent }

public sealed class Ticket
{
    private readonly List<TicketMessage> _messages = [];
    private readonly List<TicketAnalysis> _analyses = [];

    private Ticket() { }

    public Guid Id { get; private set; }
    public string ReferenceNumber { get; private set; } = "";
    public Guid CustomerId { get; private set; }
    public Guid? ApplicationId { get; private set; }
    public string Subject { get; private set; } = "";
    public TicketCategory Category { get; private set; }
    public TicketPriority Priority { get; private set; }
    public TicketStatus Status { get; private set; }
    public Guid? AssignedAgentId { get; private set; }

    /// <summary>Copied from the latest analysis so the queue can filter and sort without a join.</summary>
    public Sentiment? LatestSentiment { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<TicketMessage> Messages => _messages;
    public IReadOnlyCollection<TicketAnalysis> Analyses => _analyses;

    public static Ticket Open(
        string referenceNumber, Guid customerId, Guid? applicationId,
        string subject, TicketCategory category, string description, DateTimeOffset now)
    {
        var ticket = new Ticket
        {
            ReferenceNumber = referenceNumber,
            CustomerId = customerId,
            ApplicationId = applicationId,
            Subject = Guard.Required(subject, "Subject", 150),
            Category = category,
            Priority = TicketPriority.Normal,
            Status = TicketStatus.Open,
            CreatedAt = now,
            UpdatedAt = now,
        };
        ticket.AddMessage(MessageAuthor.Customer, customerId, description, isInternal: false, now);
        return ticket;
    }

    /// <summary>A customer reply puts a waiting or resolved ticket back in the agent's queue.</summary>
    public void ReplyAsCustomer(string body, DateTimeOffset now)
    {
        EnsureNotClosed();
        AddMessage(MessageAuthor.Customer, CustomerId, body, isInternal: false, now);
        if (Status is TicketStatus.AwaitingCustomer or TicketStatus.Resolved)
        {
            Status = AssignedAgentId is null ? TicketStatus.Open : TicketStatus.InProgress;
            ResolvedAt = null;
        }
    }

    public void ReplyAsAgent(Guid agentId, string body, DateTimeOffset now)
    {
        EnsureNotClosed();
        AssignedAgentId ??= agentId;
        AddMessage(MessageAuthor.Agent, agentId, body, isInternal: false, now);
        Status = TicketStatus.AwaitingCustomer;
        ResolvedAt = null;
    }

    /// <summary>Internal notes are visible to agents only and never change the status.</summary>
    public void AddInternalNote(Guid agentId, string body, DateTimeOffset now)
    {
        EnsureNotClosed();
        AddMessage(MessageAuthor.Agent, agentId, body, isInternal: true, now);
    }

    public void AssignTo(Guid agentId, DateTimeOffset now)
    {
        EnsureNotClosed();
        AssignedAgentId = agentId;
        if (Status == TicketStatus.Open) Status = TicketStatus.InProgress;
        UpdatedAt = now;
    }

    public void SetPriority(TicketPriority priority, DateTimeOffset now)
    {
        EnsureNotClosed();
        Priority = priority;
        UpdatedAt = now;
    }

    public void Resolve(DateTimeOffset now)
    {
        EnsureNotClosed();
        if (!_messages.Any(m => m is { Author: MessageAuthor.Agent, IsInternal: false }))
            throw new DomainException("reply_required", "Reply to the customer before resolving the ticket.");
        Status = TicketStatus.Resolved;
        ResolvedAt = now;
        UpdatedAt = now;
    }

    public void Close(DateTimeOffset now)
    {
        EnsureNotClosed();
        Status = TicketStatus.Closed;
        ResolvedAt ??= now;
        UpdatedAt = now;
    }

    /// <param name="isCurrent">False when the customer wrote again while the analysis was running.</param>
    public void RecordAnalysis(TicketAnalysis analysis, bool isCurrent)
    {
        _analyses.Add(analysis);
        if (isCurrent) LatestSentiment = analysis.Sentiment;
    }

    /// <summary>Stops an agent from answering a conversation that has moved on since they read it.</summary>
    public void EnsureUpToDate(Guid lastCustomerMessageId)
    {
        var latest = _messages.Where(m => m.Author == MessageAuthor.Customer).MaxBy(m => m.SentAt);
        if (latest?.Id != lastCustomerMessageId)
            throw new DomainException("ticket_changed", "The customer has written again. Read the new message, then send.");
    }

    private void AddMessage(MessageAuthor author, Guid authorId, string body, bool isInternal, DateTimeOffset now)
    {
        _messages.Add(new TicketMessage(author, authorId, Guard.Required(body, "Message", 4000), isInternal, now));
        UpdatedAt = now;
    }

    private void EnsureNotClosed()
    {
        if (Status == TicketStatus.Closed)
            throw new DomainException("ticket_closed", "This ticket is closed. Please open a new one.");
    }
}

public sealed class TicketMessage
{
    private TicketMessage() { }

    internal TicketMessage(MessageAuthor author, Guid authorId, string body, bool isInternal, DateTimeOffset sentAt)
    {
        Author = author;
        AuthorId = authorId;
        Body = body;
        IsInternal = isInternal;
        SentAt = sentAt;
    }

    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public MessageAuthor Author { get; private set; }
    public Guid AuthorId { get; private set; }
    public string Body { get; private set; } = "";
    public bool IsInternal { get; private set; }
    public DateTimeOffset SentAt { get; private set; }
}
