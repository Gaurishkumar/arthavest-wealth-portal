namespace WealthPortal.Domain.Operations;

public enum OutboxStatus { Pending, Processed, DeadLettered }

/// <summary>
/// Work to do after a transaction commits (send an email, analyse a ticket).
/// Saved in the same transaction as the business change, so neither can exist without the other.
/// </summary>
public sealed class OutboxMessage
{
    public const int MaxAttempts = 5;

    private OutboxMessage() { }

    public Guid Id { get; private set; }
    public string Type { get; private set; } = "";
    public string Payload { get; private set; } = "";
    public OutboxStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset AvailableAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    public static OutboxMessage Create(string type, string payload, DateTimeOffset now) => new()
    {
        Type = type,
        Payload = payload,
        Status = OutboxStatus.Pending,
        CreatedAt = now,
        AvailableAt = now,
    };

    public void MarkProcessed(DateTimeOffset now)
    {
        Status = OutboxStatus.Processed;
        ProcessedAt = now;
        LastError = null;
    }

    /// <summary>Retries after 30s, 1m, 2m, 4m, then gives up and waits for a human.</summary>
    public void MarkFailed(string error, DateTimeOffset now)
    {
        Attempts++;
        LastError = error.Length <= 500 ? error : error[..500];
        if (Attempts >= MaxAttempts)
            Status = OutboxStatus.DeadLettered;
        else
            AvailableAt = now.AddSeconds(30 * Math.Pow(2, Attempts - 1));
    }
}
