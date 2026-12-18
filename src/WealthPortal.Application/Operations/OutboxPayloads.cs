using System.Text.Json;
using WealthPortal.Domain.Operations;

namespace WealthPortal.Application.Operations;

public sealed record SendEmailPayload(Guid UserId, string Subject, string Body);

public sealed record AnalyzeTicketPayload(Guid TicketId);

public static class Outbox
{
    public const string SendEmail = "send-email";
    public const string AnalyzeTicket = "analyze-ticket";

    public static OutboxMessage Email(SendEmailPayload payload, DateTimeOffset now) =>
        OutboxMessage.Create(SendEmail, JsonSerializer.Serialize(payload), now);

    public static OutboxMessage Analysis(AnalyzeTicketPayload payload, DateTimeOffset now) =>
        OutboxMessage.Create(AnalyzeTicket, JsonSerializer.Serialize(payload), now);

    public static T Read<T>(string payload) =>
        JsonSerializer.Deserialize<T>(payload) ?? throw new InvalidOperationException("Outbox payload was empty.");
}
