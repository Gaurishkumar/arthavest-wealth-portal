using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;

namespace WealthPortal.Infrastructure.Persistence;

/// <summary>
/// Human-friendly numbers such as AV-2026-000042. A SQL sequence is safe under concurrency,
/// unlike MAX(number) + 1. Gaps are possible after a rollback and are harmless.
/// </summary>
internal sealed class ReferenceNumbers(AppDbContext db, TimeProvider clock) : IReferenceNumbers
{
    public Task<string> NextApplicationAsync(CancellationToken ct) => NextAsync("AV", AppDbContext.ApplicationNumberSequence, ct);

    public Task<string> NextTicketAsync(CancellationToken ct) => NextAsync("TK", AppDbContext.TicketNumberSequence, ct);

    private async Task<string> NextAsync(string prefix, string sequence, CancellationToken ct)
    {
        // The sequence name is one of two constants above, never user input.
#pragma warning disable EF1002
        var next = (await db.Database.SqlQueryRaw<int>($"SELECT NEXT VALUE FOR [{sequence}] AS [Value]").ToListAsync(ct))[0];
#pragma warning restore EF1002
        return $"{prefix}-{clock.GetUtcNow().Year}-{next:D6}";
    }
}
