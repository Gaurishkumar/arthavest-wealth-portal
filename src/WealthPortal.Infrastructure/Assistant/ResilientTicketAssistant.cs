using Microsoft.Extensions.Logging;
using WealthPortal.Application.Assistant;

namespace WealthPortal.Infrastructure.Assistant;

/// <summary>
/// Decorator: same interface, wraps the real provider, adds a timeout and a fallback.
/// The support desk keeps working when the AI does not.
/// </summary>
internal sealed class ResilientTicketAssistant(
    ITicketAssistant primary, RuleBasedTicketAssistant fallback, TimeSpan timeout,
    ILogger<ResilientTicketAssistant> logger) : ITicketAssistant
{
    public string Name => primary.Name;

    public async Task<AssistantResult> AnalyzeAsync(TicketContext context, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            return await primary.AnalyzeAsync(context, limit.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Type and HTTP status are enough to diagnose (429 = quota, 400/403 = key or model); messages could echo ticket text.
            logger.LogWarning("AI provider {Provider} failed with {Error} {Status}; using the rule engine",
                primary.Name, ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
            var result = await fallback.AnalyzeAsync(context, ct);
            return result with { IsFallback = true };
        }
    }
}
