using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Documents;
using WealthPortal.Domain.Applications;

namespace WealthPortal.Application.Applications;

/// <summary>Builds the detail view shared by the customer and the officer screens.</summary>
public sealed class ApplicationDetailBuilder(IAppDbContext db, IUserDirectory users)
{
    /// <param name="application">Must have Product (with requirements) and History loaded.</param>
    /// <param name="revealStaffNames">Customers see "Bank officer" rather than an employee's name.</param>
    public async Task<ApplicationDetail> BuildAsync(
        ProductApplication application, bool revealStaffNames, CancellationToken ct)
    {
        var documents = await db.Documents.AsNoTracking()
            .Where(d => d.CustomerId == application.CustomerId && d.IsCurrent)
            .ToListAsync(ct);
        var names = await users.GetAsync(application.History.Select(h => (Guid?)h.ChangedById), ct);

        string NameOf(Guid id)
        {
            if (id == application.CustomerId) return revealStaffNames ? names.GetValueOrDefault(id)?.FullName ?? "Customer" : "You";
            return revealStaffNames ? names.GetValueOrDefault(id)?.FullName ?? "Staff" : "Bank officer";
        }

        var timeline = application.History
            // Reassignment between officers is internal and not shown to customers.
            .Where(h => revealStaffNames || h.FromStatus != h.ToStatus)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new TimelineEntry(h.FromStatus, h.ToStatus, NameOf(h.ChangedById), h.Note, h.ChangedAt))
            .ToList();

        var required = application.Product.RequiredDocuments
            .Select(type => new RequiredDocumentState(type,
                documents.FirstOrDefault(d => d.Type == type) is { } found ? DocumentDto.From(found) : null))
            .ToList();

        var p = application.Product;
        return new ApplicationDetail(
            application.Id, application.ReferenceNumber, p.Id, p.Name, p.Category,
            p.MinAmount, p.MaxAmount, p.MinTenureMonths, p.MaxTenureMonths,
            application.Amount, application.TenureMonths, application.Purpose, application.Status,
            application.DecisionReason, application.CreatedAt, application.SubmittedAt, application.DecidedAt,
            application.RowVersion, required, timeline);
    }
}

internal static class ApplicationQueries
{
    /// <summary>Loads everything the domain methods need.</summary>
    public static IQueryable<ProductApplication> WithDetails(this IQueryable<ProductApplication> query) =>
        query.Include(a => a.Product).ThenInclude(p => p.DocumentRequirements)
            .Include(a => a.History);
}
