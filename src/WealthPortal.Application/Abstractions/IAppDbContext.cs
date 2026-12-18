using Microsoft.EntityFrameworkCore;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Notifications;
using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Products;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Abstractions;

/// <summary>
/// The database as the use cases see it. EF Core's DbSet already is a repository and
/// DbContext already is a unit of work, so no extra repository layer is added on top.
/// </summary>
public interface IAppDbContext
{
    DbSet<CustomerProfile> Profiles { get; }
    DbSet<Product> Products { get; }
    DbSet<KycDocument> Documents { get; }
    DbSet<ProductApplication> Applications { get; }
    DbSet<Ticket> Tickets { get; }
    DbSet<TicketMessage> TicketMessages { get; }
    DbSet<TicketAnalysis> TicketAnalyses { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<OutboxMessage> OutboxMessages { get; }
    DbSet<AuditEntry> AuditEntries { get; }

    /// <summary>Writes every tracked change in one transaction.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells EF which row version the caller last saw. If the row changed since,
    /// SaveChanges throws DbUpdateConcurrencyException, which the API returns as 409.
    /// </summary>
    void ExpectRowVersion(ProductApplication application, byte[] rowVersion);
}
