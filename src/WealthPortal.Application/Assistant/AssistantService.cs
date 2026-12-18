using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Documents;
using WealthPortal.Application.Support;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Assistant;

/// <summary>Collects context, redacts it, asks the assistant, stores the result.</summary>
public sealed class AssistantService(
    IAppDbContext db, ITicketAssistant assistant, IUserDirectory users, TimeProvider clock)
{
    /// <summary>Change this whenever the prompt or rules change, so old cached results are not reused.</summary>
    private const string PromptVersion = "2026-11-2";

    public async Task<TicketAnalysisDto> AnalyzeAsync(Guid ticketId, ReplyTone tone, bool regenerate, CancellationToken ct)
    {
        var ticket = await db.Tickets.AsNoTracking().Include(t => t.Messages)
            .SingleOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new NotFoundException("Ticket");

        var customer = (await users.GetAsync([ticket.CustomerId], ct)).GetValueOrDefault(ticket.CustomerId);
        var nameParts = (customer?.FullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var context = await BuildContextAsync(ticket, nameParts, tone, ct);
        var hash = ComputeHash(context);
        var analyzedThrough = ticket.Messages.Where(m => m.Author == MessageAuthor.Customer).Max(m => m.SentAt);

        if (!regenerate)
        {
            // Opening a ticket twice should not pay for the model twice.
            // Fallback results are not reused, so the real provider gets another chance.
            var cached = await db.TicketAnalyses.AsNoTracking()
                .Where(a => a.TicketId == ticketId && a.InputHash == hash && !a.IsFallback)
                .OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync(ct);
            if (cached is not null) return TicketAnalysisDto.From(cached);
        }

        var watch = Stopwatch.StartNew();
        var result = await assistant.AnalyzeAsync(context, ct);
        watch.Stop();

        var firstName = nameParts.FirstOrDefault() ?? "Customer";
        var insight = result.Insight;
        var analysis = TicketAnalysis.Create(
            hash, analyzedThrough, insight.Summary, insight.KeyPoints, insight.Sentiment, insight.SentimentScore, insight.SentimentReason,
            insight.SuggestedResponse.Replace(AssistantPlaceholders.CustomerName, firstName),
            insight.NextActions, tone, result.Provider, result.IsFallback,
            (int)watch.ElapsedMilliseconds, clock.GetUtcNow());

        // Load the tracked ticket only now. The AI call can take seconds, and holding the row version
        // across it would make ordinary replies fail with conflicts.
        var tracked = await db.Tickets.SingleAsync(t => t.Id == ticketId, ct);
        var movedOn = await db.TicketMessages.AnyAsync(
            m => m.TicketId == ticketId && m.Author == MessageAuthor.Customer && m.SentAt > analyzedThrough, ct);
        tracked.RecordAnalysis(analysis, isCurrent: !movedOn);
        await db.SaveChangesAsync(ct);
        return TicketAnalysisDto.From(analysis);
    }

    private async Task<TicketContext> BuildContextAsync(Ticket ticket, string[] names, ReplyTone tone, CancellationToken ct)
    {
        ContextApplication? linked = null;
        if (ticket.ApplicationId is { } applicationId)
        {
            var application = await db.Applications.AsNoTracking()
                .Include(a => a.Product).ThenInclude(p => p.DocumentRequirements)
                .SingleOrDefaultAsync(a => a.Id == applicationId, ct);
            if (application is not null)
            {
                var accepted = await db.Documents.AsNoTracking()
                    .Where(d => d.CustomerId == ticket.CustomerId && d.IsCurrent && d.Status != DocumentStatus.Rejected)
                    .Select(d => d.Type).ToListAsync(ct);
                var outstanding = application.Product.RequiredDocuments
                    .Where(t => !accepted.Contains(t)).Select(DocumentService.Label).ToList();
                linked = new ContextApplication(
                    application.ReferenceNumber, application.Product.Name, application.Status, outstanding);
            }
        }

        // Internal notes are excluded: a draft reply must never be able to leak them.
        var messages = ticket.Messages.Where(m => !m.IsInternal).OrderBy(m => m.SentAt)
            .Select(m => new ContextMessage(m.Author, PiiRedactor.Redact(m.Body, names), m.SentAt)).ToList();
        return new TicketContext(PiiRedactor.Redact(ticket.Subject, names), ticket.Category, messages, linked, tone);
    }

    private string ComputeHash(TicketContext context)
    {
        var text = new StringBuilder()
            .Append(PromptVersion).Append('|').Append(assistant.Name).Append('|').Append(context.Tone).Append('|')
            .Append(context.Category).Append('|').Append(context.Subject).Append('|')
            .Append(context.Application?.ReferenceNumber).Append(context.Application?.Status)
            .AppendJoin(',', context.Application?.OutstandingDocuments ?? []);
        foreach (var m in context.Messages)
            text.Append('|').Append(m.Author).Append(':').Append(m.Body);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
