using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Administration;

public sealed record NamedCount(string Name, int Count);

public sealed record AdminDashboard(
    int Customers, int OpenApplications, int PendingDocuments, int ActiveTickets,
    IReadOnlyList<NamedCount> ApplicationsByStatus, IReadOnlyList<NamedCount> TicketsBySentiment,
    IReadOnlyList<NamedCount> SuggestionOutcomes, int FallbackAnalyses, int TotalAnalyses,
    int PendingOutbox, int FailedOutbox);

public sealed record AuditListItem(
    long Id, string Actor, string Action, string EntityType, string EntityId, string? Details,
    string? IpAddress, string? CorrelationId, DateTimeOffset OccurredAt);

public sealed class AdminService(IAppDbContext db, IUserDirectory users)
{
    public async Task<AdminDashboard> DashboardAsync(CancellationToken ct)
    {
        var byStatus = await db.Applications.GroupBy(a => a.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var bySentiment = await db.Tickets.Where(t => t.LatestSentiment != null && t.Status != TicketStatus.Closed)
            .GroupBy(t => t.LatestSentiment).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var outcomes = await db.TicketAnalyses.GroupBy(a => a.Outcome)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);

        return new AdminDashboard(
            Customers: await db.Profiles.CountAsync(ct),
            OpenApplications: byStatus.Where(x => !x.Key.IsFinal() && x.Key != ApplicationStatus.Draft).Sum(x => x.Count),
            PendingDocuments: await db.Documents.CountAsync(d => d.IsCurrent && d.Status == DocumentStatus.Pending, ct),
            ActiveTickets: await db.Tickets.CountAsync(t => t.Status == TicketStatus.Open || t.Status == TicketStatus.InProgress, ct),
            ApplicationsByStatus: Enum.GetValues<ApplicationStatus>()
                .Select(s => new NamedCount(s.ToString(), byStatus.FirstOrDefault(x => x.Key == s)?.Count ?? 0)).ToList(),
            TicketsBySentiment: Enum.GetValues<Sentiment>()
                .Select(s => new NamedCount(s.ToString(), bySentiment.FirstOrDefault(x => x.Key == s)?.Count ?? 0)).ToList(),
            SuggestionOutcomes: Enum.GetValues<SuggestionOutcome>()
                .Select(s => new NamedCount(s.ToString(), outcomes.FirstOrDefault(x => x.Key == s)?.Count ?? 0)).ToList(),
            FallbackAnalyses: await db.TicketAnalyses.CountAsync(a => a.IsFallback, ct),
            TotalAnalyses: outcomes.Sum(x => x.Count),
            PendingOutbox: await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Pending, ct),
            FailedOutbox: await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.DeadLettered, ct));
    }

    public async Task<PagedResult<AuditListItem>> AuditAsync(
        string? action, string? entityId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action.StartsWith(action.Trim()));
        if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(a => a.EntityId == entityId.Trim());

        var paged = await query.OrderByDescending(a => a.Id).ToPagedAsync(page, pageSize, ct);
        var people = await users.GetAsync(paged.Items.Select(a => a.ActorId), ct);
        var items = paged.Items.Select(a => new AuditListItem(
            a.Id,
            a.ActorId is { } id ? people.GetValueOrDefault(id)?.FullName ?? "Unknown user" : "Not signed in",
            a.Action, a.EntityType, a.EntityId, a.Details, a.IpAddress, a.CorrelationId, a.OccurredAt)).ToList();
        return new PagedResult<AuditListItem>(items, paged.Page, paged.PageSize, paged.TotalCount);
    }
}
