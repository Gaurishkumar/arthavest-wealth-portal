using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Abstractions;

// Ports: what the use cases need from the outside world.
// Implementations live in Infrastructure (or Api for ICurrentUser) and are chosen at startup.

public interface ICurrentUser
{
    /// <summary>Throws if nobody is signed in. Use only behind [Authorize].</summary>
    Guid Id { get; }
    Guid? IdOrNull { get; }
    string? IpAddress { get; }
    string? CorrelationId { get; }
}

public interface IReferenceNumbers
{
    Task<string> NextApplicationAsync(CancellationToken ct);
    Task<string> NextTicketAsync(CancellationToken ct);
}

/// <summary>Keyed one-way hash used for equality checks on encrypted columns.</summary>
public interface IFieldHasher
{
    string Hash(string value);
}

public interface IDocumentStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

public sealed record UserSummary(Guid Id, string FullName, string Email, bool IsActive);

public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IEnumerable<Guid?> ids, CancellationToken ct);

    /// <summary>Changes the name in the current unit of work. Nothing is written until SaveChanges.</summary>
    Task SetFullNameAsync(Guid id, string fullName, CancellationToken ct);
}

/// <summary>Adds an audit entry to the current unit of work. Nothing is written until SaveChanges.</summary>
public interface IAuditTrail
{
    /// <param name="actorId">Only for sign-in and registration, where the person is known but has no token yet.</param>
    void Record(string action, string entityType, Guid entityId, string? details = null, Guid? actorId = null);
}

/// <summary>Adds an in-app notification and queues the matching email, in the current unit of work.</summary>
public interface INotifier
{
    void Notify(Guid userId, NotificationType type, string title, string body, string? link);
}

/// <summary>Processes one kind of outbox message. Must be safe to run twice (at-least-once delivery).</summary>
public interface IOutboxHandler
{
    string MessageType { get; }
    Task HandleAsync(string payload, CancellationToken ct);
}
