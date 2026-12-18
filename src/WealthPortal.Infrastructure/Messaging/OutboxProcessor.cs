using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Operations;
using WealthPortal.Infrastructure.Persistence;

namespace WealthPortal.Infrastructure.Messaging;

public sealed class OutboxOptions
{
    public const string Section = "Outbox";
    public bool WorkerEnabled { get; set; } = true;
    public int PollSeconds { get; set; } = 3;

    /// <summary>How long a claimed message is hidden from other workers. Must exceed the slowest handler.</summary>
    public int LeaseSeconds { get; set; } = 120;
}

/// <summary>Claims due messages and runs their handlers.</summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopes, IOptions<OutboxOptions> options, TimeProvider clock, ILogger<OutboxProcessor> logger)
{
    /// <summary>Takes and runs one message. Returns false when nothing is due.</summary>
    /// <remarks>
    /// One at a time on purpose. With a batch, slow messages at the front could outlast the lease of those behind
    /// them, and a second worker would send the same email again.
    /// </remarks>
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        Guid? claimed;
        await using (var scope = scopes.CreateAsyncScope())
            claimed = await ClaimAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), ct);
        if (claimed is not { } id) return false;
        await ProcessOneAsync(id, ct);
        return true;
    }

    /// <summary>
    /// One atomic statement takes a message and hides it for the lease period. Emails go before AI work, so a pile
    /// of tickets never delays an approval email.
    /// UPDLOCK stops two workers taking the same row; READPAST makes them skip each other's rows instead of waiting.
    /// No transaction is held while an email is sent. If the process dies, the lease expires and the message is retried.
    /// </summary>
    private async Task<Guid?> ClaimAsync(AppDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var lease = now.AddSeconds(options.Value.LeaseSeconds);
        var claimed = await db.Database.SqlQuery<Guid>($"""
            WITH due AS (
                SELECT TOP (1) * FROM OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE Status = 'Pending' AND AvailableAt <= {now}
                ORDER BY CASE WHEN Type = {Outbox.SendEmail} THEN 0 ELSE 1 END, CreatedAt
            )
            UPDATE due SET AvailableAt = {lease} OUTPUT inserted.Id
            """).ToListAsync(ct);
        return claimed.Count == 0 ? null : claimed[0];
    }

    private async Task ProcessOneAsync(Guid id, CancellationToken ct)
    {
        // A fresh scope per message: one failure cannot leave half-tracked entities for the next message.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, ct);
        string? error = null;
        try
        {
            var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().SingleOrDefault(h => h.MessageType == message.Type)
                ?? throw new InvalidOperationException($"No handler for outbox type '{message.Type}'.");
            await handler.HandleAsync(message.Payload, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // shutting down; the lease will expire
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Outbox message {MessageId} of type {Type} failed", id, message.Type);
            error = ex.GetType().Name + ": " + ex.Message;
        }

        await using var finish = scopes.CreateAsyncScope();
        var finishDb = finish.ServiceProvider.GetRequiredService<AppDbContext>();
        var tracked = await finishDb.OutboxMessages.SingleAsync(m => m.Id == id, ct);
        if (error is null) tracked.MarkProcessed(clock.GetUtcNow());
        else tracked.MarkFailed(error, clock.GetUtcNow());
        await finishDb.SaveChangesAsync(ct);
    }
}

internal sealed class OutboxWorker(
    OutboxProcessor processor, IOptions<OutboxOptions> options, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    // Drain fully before sleeping again.
                    while (await processor.ProcessNextAsync(stoppingToken)) { }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // For example the database is briefly unavailable. The worker must survive it.
                    logger.LogError(ex, "Outbox polling failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }
}
