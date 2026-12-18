using System.ComponentModel.DataAnnotations;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;

namespace WealthPortal.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>"File" or "Ses".</summary>
    [RegularExpression("^(File|Ses)$")] public string Provider { get; set; } = "File";
    public string FromAddress { get; set; } = "no-reply@arthavest.test";
    public string DropFolder { get; set; } = "App_Data/mail";
}

/// <summary>Development: writes each email to a text file so you can open and read it.</summary>
internal sealed class FileEmailSender(IOptions<EmailOptions> options, TimeProvider clock, ILogger<FileEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var folder = Directory.CreateDirectory(options.Value.DropFolder).FullName;
        var name = $"{clock.GetUtcNow():yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.txt";
        await File.WriteAllTextAsync(Path.Combine(folder, name),
            $"From: {options.Value.FromAddress}\nTo: {to}\nSubject: {subject}\n\n{body}\n", ct);
        logger.LogInformation("Email written to {File}", name);
    }
}

/// <summary>Production: Amazon SES. The From address must be a verified identity.</summary>
internal sealed class SesEmailSender(IAmazonSimpleEmailServiceV2 ses, IOptions<EmailOptions> options) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct) =>
        ses.SendEmailAsync(new SendEmailRequest
        {
            FromEmailAddress = options.Value.FromAddress,
            Destination = new Destination { ToAddresses = [to] },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = subject, Charset = "UTF-8" },
                    Body = new Body { Text = new Content { Data = body, Charset = "UTF-8" } },
                },
            },
        }, ct);
}
