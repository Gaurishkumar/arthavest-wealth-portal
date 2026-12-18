using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Profiles;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Applications;

/// <summary>What a KYC officer can do. Reachable only through the officer policy.</summary>
public sealed class ReviewService(
    IAppDbContext db, ICurrentUser user, IUserDirectory users, ApplicationDetailBuilder details,
    IAuditTrail audit, INotifier notifier, TimeProvider clock)
{
    public async Task<ReviewSummary> SummaryAsync(CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-7);
        var me = user.Id;
        return new ReviewSummary(
            await db.Applications.CountAsync(a => a.Status == ApplicationStatus.Submitted, ct),
            await db.Applications.CountAsync(a => a.Status == ApplicationStatus.UnderReview && a.AssignedOfficerId == me, ct),
            await db.Applications.CountAsync(a => a.Status == ApplicationStatus.InfoRequired, ct),
            await db.Applications.CountAsync(a => a.DecidedAt >= since, ct));
    }

    public async Task<PagedResult<ReviewListItem>> ListAsync(
        ApplicationStatus? status, bool mine, string? search, int page, int pageSize, CancellationToken ct)
    {
        // Drafts are private to the customer until submitted.
        var query = db.Applications.AsNoTracking().Where(a => a.Status != ApplicationStatus.Draft);
        if (status is not null) query = query.Where(a => a.Status == status);
        if (mine) query = query.Where(a => a.AssignedOfficerId == user.Id);

        var joined = query.Join(db.Profiles, a => a.CustomerId, p => p.UserId, (a, p) => new { a, p });
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            joined = joined.Where(x => x.a.ReferenceNumber.Contains(term) || x.p.FullName.Contains(term));
        }

        // Oldest first: the customer who has waited longest is served first.
        var paged = await joined
            .OrderBy(x => x.a.SubmittedAt).ThenBy(x => x.a.Id)
            .Select(x => new ReviewListItem(
                x.a.Id, x.a.ReferenceNumber, x.p.FullName, x.a.Product.Name, x.a.Product.Category,
                x.a.Amount, x.a.Status, x.a.AssignedOfficerId, null, x.a.SubmittedAt))
            .ToPagedAsync(page, pageSize, ct);

        var names = await users.GetAsync(paged.Items.Select(i => i.AssignedOfficerId), ct);
        return paged with
        {
            Items = paged.Items.Select(i => i.AssignedOfficerId is { } id
                ? i with { AssignedOfficerName = names.GetValueOrDefault(id)?.FullName }
                : i).ToList(),
        };
    }

    public async Task<ReviewDetail> GetAsync(Guid id, CancellationToken ct) =>
        await BuildAsync(await FindAsync(id, ct), ct);

    public async Task<ReviewDetail> AssignToMeAsync(Guid id, CancellationToken ct)
    {
        var application = await FindAsync(id, ct);
        var firstReview = application.Status == ApplicationStatus.Submitted;
        application.AssignTo(user.Id, clock.GetUtcNow());
        audit.Record("application.assigned", nameof(ProductApplication), id, application.ReferenceNumber);
        if (firstReview)
        {
            notifier.Notify(application.CustomerId, NotificationType.ApplicationUnderReview,
                $"Application {application.ReferenceNumber} is under review",
                $"A bank officer has started reviewing your application for {application.Product.Name}.",
                $"/applications/{id}");
        }
        await db.SaveChangesAsync(ct);
        return await BuildAsync(application, ct);
    }

    public async Task<ReviewDetail> RequestInfoAsync(Guid id, ReasonRequest request, CancellationToken ct)
    {
        var application = await FindForDecisionAsync(id, request.RowVersion, ct);
        application.RequestInfo(user.Id, request.Reason, clock.GetUtcNow());
        audit.Record("application.info_requested", nameof(ProductApplication), id, application.ReferenceNumber);
        notifier.Notify(application.CustomerId, NotificationType.ApplicationInfoRequired,
            $"Action needed on application {application.ReferenceNumber}",
            $"We need something more to continue: {request.Reason.Trim()}",
            $"/applications/{id}");
        await db.SaveChangesAsync(ct);
        return await BuildAsync(application, ct);
    }

    public async Task<ReviewDetail> ApproveAsync(Guid id, ApproveRequest request, CancellationToken ct)
    {
        var application = await FindForDecisionAsync(id, request.RowVersion, ct);
        var documents = await CurrentDocumentsAsync(application.CustomerId, ct);
        var profile = await db.Profiles.AsNoTracking().SingleAsync(p => p.UserId == application.CustomerId, ct);
        application.Approve(user.Id, profile, documents, request.Note, clock.GetUtcNow());
        audit.Record("application.approved", nameof(ProductApplication), id, application.ReferenceNumber);
        notifier.Notify(application.CustomerId, NotificationType.ApplicationApproved,
            $"Application {application.ReferenceNumber} approved",
            $"Good news. Your application for {application.Product.Name} has been approved.",
            $"/applications/{id}");
        await db.SaveChangesAsync(ct);
        return await BuildAsync(application, ct);
    }

    public async Task<ReviewDetail> RejectAsync(Guid id, ReasonRequest request, CancellationToken ct)
    {
        var application = await FindForDecisionAsync(id, request.RowVersion, ct);
        application.Reject(user.Id, request.Reason, clock.GetUtcNow());
        audit.Record("application.rejected", nameof(ProductApplication), id, application.ReferenceNumber);
        notifier.Notify(application.CustomerId, NotificationType.ApplicationRejected,
            $"Application {application.ReferenceNumber} was not approved",
            $"We could not approve your application for {application.Product.Name}. Reason: {application.DecisionReason}",
            $"/applications/{id}");
        await db.SaveChangesAsync(ct);
        return await BuildAsync(application, ct);
    }

    private async Task<ProductApplication> FindAsync(Guid id, CancellationToken ct) =>
        await db.Applications.WithDetails()
            .SingleOrDefaultAsync(a => a.Id == id && a.Status != ApplicationStatus.Draft, ct)
        ?? throw new NotFoundException("Application");

    private async Task<ProductApplication> FindForDecisionAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var application = await FindAsync(id, ct);
        db.ExpectRowVersion(application, rowVersion);
        return application;
    }

    private Task<List<KycDocument>> CurrentDocumentsAsync(Guid customerId, CancellationToken ct) =>
        db.Documents.Where(d => d.CustomerId == customerId && d.IsCurrent).ToListAsync(ct);

    private async Task<ReviewDetail> BuildAsync(ProductApplication application, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().SingleAsync(p => p.UserId == application.CustomerId, ct);
        var people = await users.GetAsync([application.CustomerId, application.AssignedOfficerId], ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return new ReviewDetail(
            await details.BuildAsync(application, revealStaffNames: true, ct),
            ProfileDto.From(profile),
            people.GetValueOrDefault(application.CustomerId)?.Email ?? "",
            application.AssignedOfficerId,
            application.AssignedOfficerId is { } officer ? people.GetValueOrDefault(officer)?.FullName : null,
            application.Product.CheckEligibility(profile, today));
    }
}
