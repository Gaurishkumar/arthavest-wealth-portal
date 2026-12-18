using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Operations;
using WealthPortal.Domain.Support;

namespace WealthPortal.Application.Assistant;

/// <summary>Analyses new customer messages in the background so the queue shows sentiment before anyone opens the ticket.</summary>
public sealed class AnalyzeTicketOutboxHandler(AssistantService assistant) : IOutboxHandler
{
    public string MessageType => Outbox.AnalyzeTicket;

    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        var message = Outbox.Read<AnalyzeTicketPayload>(payload);
        try
        {
            // Safe to run twice: the second run finds the stored result by its input hash.
            await assistant.AnalyzeAsync(message.TicketId, ReplyTone.Professional, regenerate: false, ct);
        }
        catch (NotFoundException)
        {
            // Nothing left to analyse.
        }
    }
}
