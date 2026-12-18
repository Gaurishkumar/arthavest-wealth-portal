namespace WealthPortal.Domain.Operations;

/// <summary>Append-only record of who did what. No update or delete methods on purpose.</summary>
public sealed class AuditEntry
{
    private AuditEntry() { }

    public long Id { get; private set; }
    public Guid? ActorId { get; private set; }
    public string Action { get; private set; } = "";
    public string EntityType { get; private set; } = "";
    public string EntityId { get; private set; } = "";
    public string? Details { get; private set; }
    public string? IpAddress { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditEntry Create(
        Guid? actorId, string action, string entityType, string entityId,
        string? details, string? ipAddress, string? correlationId, DateTimeOffset now) => new()
        {
            ActorId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is { Length: > 1000 } ? details[..1000] : details,
            IpAddress = ipAddress,
            CorrelationId = correlationId,
            OccurredAt = now,
        };
}
