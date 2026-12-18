using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Notifications;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Support;

/// <summary>The support agent's side of tickets.</summary>
public sealed class SupportDeskService(
    IAppDbContext db, ICurrentUser user, IUserDirectory users, IAuditTrail audit,
    INotifier notifier, TimeProvider clock)
{
    private static readonly TicketStatus[] NeedsWork = [TicketStatus.Open, TicketStatus.InProgress];

    public async Task<SupportSummary> SummaryAsync(CancellationToken ct)
    {
        var me = user.Id;
        var active = db.Tickets.Where(t => NeedsWork.Contains(t.Status));
        return new SupportSummary(
            await active.CountAsync(ct),
            await active.CountAsync(t => t.AssignedAgentId == me, ct),
            await db.Tickets.CountAsync(t => t.Status == TicketStatus.AwaitingCustomer, ct),
            await active.CountAsync(t =>
                t.LatestSentiment == Sentiment.Negative || t.LatestSentiment == Sentiment.VeryNegative, ct));
    }

    public async Task<PagedResult<AgentTicketListItem>> ListAsync(
        TicketStatus? status, Sentiment? sentiment, bool mine, string? search, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Tickets.AsNoTracking();
        query = status is not null
            ? query.Where(t => t.Status == status)
            : query.Where(t => t.Status != TicketStatus.Closed);
        if (sentiment is not null) query = query.Where(t => t.LatestSentiment == sentiment);
        if (mine) query = query.Where(t => t.AssignedAgentId == user.Id);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(t => t.ReferenceNumber.Contains(term) || t.Subject.Contains(term));
        }

        // Enums are stored as text, so urgency order has to be spelled out for SQL.
        var paged = await query
            .OrderBy(t => t.Priority == TicketPriority.Urgent ? 0
                : t.Priority == TicketPriority.High ? 1
                : t.Priority == TicketPriority.Normal ? 2 : 3)
            .ThenBy(t => t.UpdatedAt).ThenBy(t => t.Id)
            .Select(t => new AgentTicketListItem(
                t.Id, t.ReferenceNumber, t.Subject, t.Category, t.Status, t.Priority, t.LatestSentiment,
                t.CustomerId, null, t.AssignedAgentId, null, t.CreatedAt, t.UpdatedAt))
            .ToPagedAsync(page, pageSize, ct);

        var people = await users.GetAsync(
            paged.Items.SelectMany(i => new Guid?[] { i.CustomerId, i.AssignedAgentId }), ct);
        return paged with
        {
            Items = paged.Items.Select(i => i with
            {
                CustomerName = people.GetValueOrDefault(i.CustomerId)?.FullName,
                AssignedAgentName = i.AssignedAgentId is { } agent ? people.GetValueOrDefault(agent)?.FullName : null,
            }).ToList(),
        };
    }

    public async Task<AgentTicketDetail> GetAsync(Guid id, CancellationToken ct) =>
        await BuildAsync(await FindAsync(id, ct), ct);

    public async Task<AgentTicketDetail> AssignToMeAsync(Guid id, CancellationToken ct)
    {
        var ticket = await FindAsync(id, ct);
        ticket.AssignTo(user.Id, clock.GetUtcNow());
        audit.Record("ticket.assigned", nameof(Ticket), id, ticket.ReferenceNumber);
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    public async Task<AgentTicketDetail> ReplyAsync(Guid id, AgentReplyRequest request, CancellationToken ct)
    {
        var ticket = await FindAsync(id, ct);
        var now = clock.GetUtcNow();
        if (request.IsInternal)
        {
            ticket.AddInternalNote(user.Id, request.Body, now);
        }
        else
        {
            ticket.EnsureUpToDate(request.LastCustomerMessageId);
            ticket.ReplyAsAgent(user.Id, request.Body, now);
            if (request.AnalysisId is { } analysisId)
            {
                var analysis = await db.TicketAnalyses
                    .SingleOrDefaultAsync(a => a.Id == analysisId && a.TicketId == id, ct)
                    ?? throw new NotFoundException("Analysis");
                analysis.RecordReply(request.Body);
            }
            notifier.Notify(ticket.CustomerId, NotificationType.TicketReply,
                $"New reply on ticket {ticket.ReferenceNumber}",
                "Our support team has replied to your ticket. Sign in to read it.",
                $"/support/{id}");
        }
        audit.Record(request.IsInternal ? "ticket.note_added" : "ticket.replied", nameof(Ticket), id);
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    public async Task<AgentTicketDetail> SetPriorityAsync(Guid id, TicketPriority priority, CancellationToken ct)
    {
        var ticket = await FindAsync(id, ct);
        ticket.SetPriority(priority, clock.GetUtcNow());
        audit.Record("ticket.priority_changed", nameof(Ticket), id, priority.ToString());
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    public async Task<AgentTicketDetail> ResolveAsync(Guid id, ResolveTicketRequest request, CancellationToken ct)
    {
        var ticket = await FindAsync(id, ct);
        ticket.EnsureUpToDate(request.LastCustomerMessageId);
        ticket.Resolve(clock.GetUtcNow());
        audit.Record("ticket.resolved", nameof(Ticket), id, ticket.ReferenceNumber);
        notifier.Notify(ticket.CustomerId, NotificationType.TicketResolved,
            $"Ticket {ticket.ReferenceNumber} resolved",
            "We have marked your ticket as resolved. Reply on the ticket if you still need help.",
            $"/support/{id}");
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    private async Task<Ticket> FindAsync(Guid id, CancellationToken ct) =>
        await db.Tickets.Include(t => t.Messages).SingleOrDefaultAsync(t => t.Id == id, ct)
        ?? throw new NotFoundException("Ticket");

    private async Task<AgentTicketDetail> BuildAsync(Ticket ticket, CancellationToken ct)
    {
        var people = await users.GetAsync(
            ticket.Messages.Select(m => (Guid?)m.AuthorId).Append(ticket.CustomerId).Append(ticket.AssignedAgentId), ct);

        var application = ticket.ApplicationId is null ? null : await db.Applications.AsNoTracking()
            .Where(a => a.Id == ticket.ApplicationId)
            .Select(a => new LinkedApplication(a.ReferenceNumber, a.Product.Name, a.Status, a.SubmittedAt))
            .SingleOrDefaultAsync(ct);

        var latest = await db.TicketAnalyses.AsNoTracking()
            .Where(a => a.TicketId == ticket.Id)
            .OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync(ct);

        var messages = ticket.Messages.OrderBy(m => m.SentAt).Select(m => new TicketMessageDto(
            m.Id, m.Author, people.GetValueOrDefault(m.AuthorId)?.FullName ?? "Unknown",
            m.Body, m.IsInternal, m.SentAt)).ToList();

        var customer = people.GetValueOrDefault(ticket.CustomerId);
        return new AgentTicketDetail(
            ticket.Id, ticket.ReferenceNumber, ticket.Subject, ticket.Category, ticket.Status, ticket.Priority,
            ticket.CustomerId, customer?.FullName ?? "Unknown", customer?.Email ?? "",
            ticket.AssignedAgentId,
            ticket.AssignedAgentId is { } agent ? people.GetValueOrDefault(agent)?.FullName : null,
            application, ticket.CreatedAt, ticket.UpdatedAt, messages,
            latest is null ? null : TicketAnalysisDto.From(latest));
    }
}
