using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Operations;
using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Support;

/// <summary>The customer's side of support. Internal notes and AI output never leave through here.</summary>
public sealed class TicketService(
    IAppDbContext db, ICurrentUser user, IReferenceNumbers references, IAuditTrail audit, TimeProvider clock)
{
    public Task<PagedResult<TicketListItem>> ListAsync(int page, int pageSize, CancellationToken ct) =>
        db.Tickets.AsNoTracking()
            .Where(t => t.CustomerId == user.Id)
            .OrderByDescending(t => t.UpdatedAt).ThenBy(t => t.Id)
            .Select(t => new TicketListItem(
                t.Id, t.ReferenceNumber, t.Subject, t.Category, t.Status, t.CreatedAt, t.UpdatedAt))
            .ToPagedAsync(page, pageSize, ct);

    public async Task<TicketDetail> GetAsync(Guid id, CancellationToken ct) =>
        await BuildAsync(await FindMineAsync(id, ct), ct);

    public async Task<TicketDetail> CreateAsync(CreateTicketRequest request, CancellationToken ct)
    {
        // Linking to somebody else's application must not be possible.
        if (request.ApplicationId is { } applicationId &&
            !await db.Applications.AnyAsync(a => a.Id == applicationId && a.CustomerId == user.Id, ct))
            throw new NotFoundException("Application");

        var now = clock.GetUtcNow();
        var ticket = Ticket.Open(
            await references.NextTicketAsync(ct), user.Id, request.ApplicationId,
            request.Subject, request.Category, request.Description, now);
        db.Tickets.Add(ticket);
        db.OutboxMessages.Add(Outbox.Analysis(new AnalyzeTicketPayload(ticket.Id), now));
        audit.Record("ticket.opened", nameof(Ticket), ticket.Id, ticket.ReferenceNumber);
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    public async Task<TicketDetail> ReplyAsync(Guid id, TicketReplyRequest request, CancellationToken ct)
    {
        var ticket = await FindMineAsync(id, ct);
        var now = clock.GetUtcNow();
        ticket.ReplyAsCustomer(request.Body, now);

        // One waiting analysis covers any number of quick messages. A job already being worked on has its
        // AvailableAt in the future (the lease), so it does not count as waiting.
        var job = Outbox.Analysis(new AnalyzeTicketPayload(ticket.Id), now);
        var waiting = await db.OutboxMessages.AnyAsync(m =>
            m.Status == OutboxStatus.Pending && m.AvailableAt <= now && m.Type == job.Type && m.Payload == job.Payload, ct);
        if (!waiting) db.OutboxMessages.Add(job);
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    public async Task<TicketDetail> CloseAsync(Guid id, CancellationToken ct)
    {
        var ticket = await FindMineAsync(id, ct);
        ticket.Close(clock.GetUtcNow());
        audit.Record("ticket.closed", nameof(Ticket), id, ticket.ReferenceNumber);
        await db.SaveChangesAsync(ct);
        return await BuildAsync(ticket, ct);
    }

    private async Task<Ticket> FindMineAsync(Guid id, CancellationToken ct) =>
        await db.Tickets.Include(t => t.Messages)
            .SingleOrDefaultAsync(t => t.Id == id && t.CustomerId == user.Id, ct)
        ?? throw new NotFoundException("Ticket");

    private async Task<TicketDetail> BuildAsync(Ticket ticket, CancellationToken ct)
    {
        var reference = ticket.ApplicationId is null ? null : await db.Applications
            .Where(a => a.Id == ticket.ApplicationId).Select(a => a.ReferenceNumber).SingleOrDefaultAsync(ct);
        var messages = ticket.Messages
            .Where(m => !m.IsInternal)
            .OrderBy(m => m.SentAt)
            .Select(m => new TicketMessageDto(
                m.Id, m.Author, m.Author == MessageAuthor.Customer ? "You" : "Support team", m.Body, false, m.SentAt))
            .ToList();
        return new TicketDetail(
            ticket.Id, ticket.ReferenceNumber, ticket.Subject, ticket.Category, ticket.Status,
            ticket.ApplicationId, reference, ticket.CreatedAt, messages);
    }
}
