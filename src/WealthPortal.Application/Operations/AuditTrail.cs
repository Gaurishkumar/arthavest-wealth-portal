using WealthPortal.Application.Abstractions;
using WealthPortal.Domain.Operations;

namespace WealthPortal.Application.Operations;

public sealed class AuditTrail(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IAuditTrail
{
    public void Record(string action, string entityType, Guid entityId, string? details = null, Guid? actorId = null) =>
        db.AuditEntries.Add(AuditEntry.Create(
            actorId ?? user.IdOrNull, action, entityType, entityId.ToString(), details,
            user.IpAddress, user.CorrelationId, clock.GetUtcNow()));
}
