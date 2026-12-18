using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using WealthPortal.Application.Assistant;

namespace WealthPortal.Infrastructure.Assistant;

/// <summary>
/// Google's Gemini API, called over plain HTTPS (no extra package). Same prompt and JSON schema as Claude,
/// so the rest of the app cannot tell the two apart. Free-tier data may be read by Google: use test data only.
/// </summary>
internal sealed class GeminiTicketAssistant(HttpClient http, string model, string apiKey) : ITicketAssistant
{
    public string Name => $"Gemini ({model})";

    /// <summary>One client for the life of the app. A fresh connection every 2 minutes picks up DNS changes.</summary>
    public static HttpClient CreateHttpClient() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
        {
            BaseAddress = new Uri("https://generativelanguage.googleapis.com/"),
        };

    public async Task<AssistantResult> AnalyzeAsync(TicketContext context, CancellationToken ct)
    {
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = AssistantPrompt.System } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = AssistantPrompt.BuildUserMessage(context) } } } },
            generationConfig = new
            {
                responseMimeType = "application/json",
                responseJsonSchema = AssistantPrompt.OutputSchema,
                maxOutputTokens = 8192,
            },
        };

        // The key goes in a header, never in the URL, so it cannot end up in logs.
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-goog-api-key", apiKey);

        using var response = await http.SendAsync(request, ct);
        // 429 = free-tier quota used up, 400/403 = bad key or model. The status code is enough; the body is not logged.
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gemini returned {(int)response.StatusCode}.", null, response.StatusCode);

        var reply = await response.Content.ReadFromJsonAsync<GeminiReply>(ct)
            ?? throw new InvalidOperationException("Empty reply from Gemini.");
        if (reply.PromptFeedback?.BlockReason is { } blocked)
            throw new InvalidOperationException($"Gemini blocked the prompt: {blocked}");

        var candidate = reply.Candidates?.FirstOrDefault()
            ?? throw new InvalidOperationException("Gemini returned no answer.");
        // Anything but a normal stop (length limit, safety) means the JSON cannot be trusted.
        if (candidate.FinishReason != "STOP")
            throw new InvalidOperationException($"Gemini stopped early: {candidate.FinishReason}");

        var text = string.Concat((candidate.Content?.Parts ?? []).Where(p => p.Thought != true).Select(p => p.Text));
        return new AssistantResult(AssistantPrompt.Parse(text), Name, IsFallback: false);
    }

    // Only the fields we read. Unknown fields are ignored, so new ones from Google do not break us.
    private sealed record GeminiReply(List<Candidate>? Candidates, PromptFeedback? PromptFeedback);
    private sealed record Candidate(GeminiContent? Content, string? FinishReason);
    private sealed record GeminiContent(List<Part>? Parts);
    private sealed record Part(string? Text, [property: JsonPropertyName("thought")] bool? Thought);
    private sealed record PromptFeedback(string? BlockReason);
}
