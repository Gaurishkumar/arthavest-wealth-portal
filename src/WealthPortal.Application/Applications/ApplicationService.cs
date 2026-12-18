using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Common;
using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Applications;

/// <summary>What a customer can do with their own applications. Every query filters by the signed-in customer.</summary>
public sealed class ApplicationService(
    IAppDbContext db, ICurrentUser user, IReferenceNumbers references, ApplicationDetailBuilder details,
    IAuditTrail audit, INotifier notifier, TimeProvider clock)
{
    public Task<PagedResult<ApplicationListItem>> ListAsync(int page, int pageSize, CancellationToken ct) =>
        db.Applications.AsNoTracking()
            .Where(a => a.CustomerId == user.Id)
            .OrderByDescending(a => a.UpdatedAt).ThenBy(a => a.Id)
            .Select(a => new ApplicationListItem(
                a.Id, a.ReferenceNumber, a.Product.Name, a.Product.Category, a.Amount, a.TenureMonths,
                a.Status, a.CreatedAt, a.UpdatedAt, a.SubmittedAt))
            .ToPagedAsync(page, pageSize, ct);

    public async Task<ApplicationDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var application = await db.Applications.AsNoTracking().WithDetails()
            .SingleOrDefaultAsync(a => a.Id == id && a.CustomerId == user.Id, ct)
            ?? throw new NotFoundException("Application");
        return await details.BuildAsync(application, revealStaffNames: false, ct);
    }

    public async Task<ApplicationDetail> CreateAsync(CreateApplicationRequest request, CancellationToken ct)
    {
        if (!await db.Profiles.AnyAsync(p => p.UserId == user.Id, ct))
            throw new DomainException("profile_incomplete", "Complete your profile before applying.");

        var product = await db.Products.Include(p => p.DocumentRequirements)
            .SingleOrDefaultAsync(p => p.Id == request.ProductId, ct)
            ?? throw new NotFoundException("Product");

        // Friendly check first. The filtered unique index is the real guarantee if two requests race.
        var open = await db.Applications.AnyAsync(a =>
            a.CustomerId == user.Id && a.ProductId == product.Id &&
            a.Status != ApplicationStatus.Approved && a.Status != ApplicationStatus.Rejected &&
            a.Status != ApplicationStatus.Withdrawn, ct);
        if (open)
            throw new ConflictException("application_open", "You already have an open application for this product.");

        var application = ProductApplication.CreateDraft(
            await references.NextApplicationAsync(ct), user.Id, product,
            request.Amount, request.TenureMonths, request.Purpose, clock.GetUtcNow());
        db.Applications.Add(application);
        audit.Record("application.created", nameof(ProductApplication), application.Id, application.ReferenceNumber);
        await db.SaveChangesAsync(ct);
        return await details.BuildAsync(application, revealStaffNames: false, ct);
    }

    public async Task<ApplicationDetail> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken ct)
    {
        var application = await FindMineAsync(id, ct);
        application.EditTerms(request.Amount, request.TenureMonths, request.Purpose, clock.GetUtcNow());
        audit.Record("application.edited", nameof(ProductApplication), id);
        await db.SaveChangesAsync(ct);
        return await details.BuildAsync(application, revealStaffNames: false, ct);
    }

    public async Task<ApplicationDetail> SubmitAsync(Guid id, CancellationToken ct)
    {
        var application = await FindMineAsync(id, ct);
        var profile = await db.Profiles.SingleOrDefaultAsync(p => p.UserId == user.Id, ct)
            ?? throw new DomainException("profile_incomplete", "Complete your profile before applying.");
        var documents = await db.Documents.Where(d => d.CustomerId == user.Id && d.IsCurrent).ToListAsync(ct);

        application.Submit(profile, documents, clock.GetUtcNow());
        audit.Record("application.submitted", nameof(ProductApplication), id, application.ReferenceNumber);
        notifier.Notify(user.Id, NotificationType.ApplicationSubmitted,
            $"Application {application.ReferenceNumber} submitted",
            $"We received your application for {application.Product.Name}. We will notify you when a bank officer starts the review.",
            $"/applications/{id}");
        await db.SaveChangesAsync(ct);
        return await details.BuildAsync(application, revealStaffNames: false, ct);
    }

    public async Task<ApplicationDetail> WithdrawAsync(Guid id, CancellationToken ct)
    {
        var application = await FindMineAsync(id, ct);
        application.Withdraw(clock.GetUtcNow());
        audit.Record("application.withdrawn", nameof(ProductApplication), id, application.ReferenceNumber);
        await db.SaveChangesAsync(ct);
        return await details.BuildAsync(application, revealStaffNames: false, ct);
    }

    private async Task<ProductApplication> FindMineAsync(Guid id, CancellationToken ct) =>
        await db.Applications.WithDetails().SingleOrDefaultAsync(a => a.Id == id && a.CustomerId == user.Id, ct)
        ?? throw new NotFoundException("Application");
}
