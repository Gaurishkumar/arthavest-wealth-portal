using Anthropic;
using Anthropic.Models.Messages;
using WealthPortal.Application.Assistant;

namespace WealthPortal.Infrastructure.Assistant;

/// <summary>Claude on Amazon Bedrock. AWS credentials come from the standard chain (IAM role in production).</summary>
internal sealed class BedrockTicketAssistant(IAnthropicClient client, string model) : ITicketAssistant
{
    public string Name => $"Claude on Bedrock ({model})";

    public async Task<AssistantResult> AnalyzeAsync(TicketContext context, CancellationToken ct)
    {
        var response = await client.Messages.Create(new MessageCreateParams
        {
            Model = model,
            MaxTokens = 16000,
            System = AssistantPrompt.System,
            Messages = [new UserMessageParam { Content = AssistantPrompt.BuildUserMessage(context) }],
            OutputConfig = new OutputConfig
            {
                // An agent is waiting, and summarising one ticket is not a hard problem.
                Effort = Effort.Low,
                Format = new JsonOutputFormat { Schema = AssistantPrompt.OutputSchema },
            },
        }, ct);

        // Anything but a normal end (refusal, length limit) means the JSON cannot be trusted.
        if (response.StopReason is null || response.StopReason != StopReason.EndTurn)
            throw new InvalidOperationException($"Model stopped early: {response.StopReason}");

        var text = string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(b => b.Text));
        return new AssistantResult(AssistantPrompt.Parse(text), Name, IsFallback: false);
    }
}
