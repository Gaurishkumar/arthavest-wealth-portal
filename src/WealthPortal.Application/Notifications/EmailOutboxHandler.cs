using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Operations;

namespace WealthPortal.Application.Notifications;

public sealed class EmailOutboxHandler(IUserDirectory users, IEmailSender email) : IOutboxHandler
{
    public string MessageType => Outbox.SendEmail;

    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        var message = Outbox.Read<SendEmailPayload>(payload);
        var found = await users.GetAsync([message.UserId], ct);
        // A deactivated or missing user simply gets no email; retrying would not help.
        if (found.TryGetValue(message.UserId, out var user) && user.IsActive)
            await email.SendAsync(user.Email, message.Subject, message.Body, ct);
    }
}
