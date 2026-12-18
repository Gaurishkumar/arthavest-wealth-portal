using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Assistant;
using WealthPortal.Domain.Support;
using WealthPortal.Infrastructure.Assistant;

namespace WealthPortal.UnitTests.Assistant;

/// <summary>
/// Runs our Gemini adapter against a fake HTTP endpoint.
/// This checks the request we send and how we read the answer, but not Google itself.
/// </summary>
public class GeminiTicketAssistantTests
{
    private static readonly TicketContext Context = new(
        "Card", TicketCategory.Account,
        [new ContextMessage(MessageAuthor.Customer, "My card has not arrived.", DateTimeOffset.UnixEpoch)],
        null, ReplyTone.Empathetic);

    private const string GoodOutput = """
        {"summary":"Card is late.","key_points":["No card"],"sentiment":"Negative","sentiment_score":-0.4,
         "sentiment_reason":"late","suggested_response":"Dear {{customer_name}}, checking.",
         "next_actions":[{"type":"ReplyToCustomer","title":"Reply","reason":"inform"}]}
        """;

    [Fact]
    public async Task Sends_the_key_in_a_header_with_the_schema_and_reads_the_answer()
    {
        var http = new FakeHttp(HttpStatusCode.OK, Reply(GoodOutput));
        var assistant = Assistant(http);

        var result = await assistant.AnalyzeAsync(Context, CancellationToken.None);

        Assert.Equal("Card is late.", result.Insight.Summary);
        Assert.Equal("Gemini (gemini-test)", result.Provider);
        Assert.False(result.IsFallback);

        var request = http.LastRequest!;
        Assert.Equal("https://gemini.test/v1beta/models/gemini-test:generateContent", request.RequestUri!.ToString());
        Assert.Equal("secret-key", request.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("secret-key", request.RequestUri.ToString()); // never in the URL, where logs could keep it

        using var sent = JsonDocument.Parse(http.LastBody!);
        var config = sent.RootElement.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.False(config.GetProperty("responseJsonSchema").GetProperty("additionalProperties").GetBoolean());
        Assert.Contains("support agents at Arthavest",
            sent.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Contains("My card has not arrived.",
            sent.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Thought_parts_are_ignored()
    {
        var reply = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new
                {
                    content = new { role = "model", parts = new object[] { new { text = "thinking...", thought = true }, new { text = GoodOutput } } },
                    finishReason = "STOP",
                },
            },
        });
        var result = await Assistant(new FakeHttp(HttpStatusCode.OK, reply)).AnalyzeAsync(Context, CancellationToken.None);
        Assert.Equal("Card is late.", result.Insight.Summary);
    }

    [Theory]
    [InlineData("MAX_TOKENS")]
    [InlineData("SAFETY")]
    public async Task Any_abnormal_finish_is_an_error(string finishReason) =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Assistant(new FakeHttp(HttpStatusCode.OK, Reply(GoodOutput, finishReason))).AnalyzeAsync(Context, CancellationToken.None));

    [Fact]
    public async Task A_blocked_prompt_is_an_error() =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Assistant(new FakeHttp(HttpStatusCode.OK, """{"promptFeedback":{"blockReason":"SAFETY"}}""")).AnalyzeAsync(Context, CancellationToken.None));

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)] // free-tier quota used up
    [InlineData(HttpStatusCode.Forbidden)]       // wrong key
    public async Task Http_errors_are_errors(HttpStatusCode status) =>
        await Assert.ThrowsAsync<HttpRequestException>(
            () => Assistant(new FakeHttp(status, """{"error":{"message":"no"}}""")).AnalyzeAsync(Context, CancellationToken.None));

    [Fact]
    public void Gemini_without_a_key_stops_the_app_at_startup()
    {
        var options = new AssistantOptions { Provider = "Gemini", GeminiApiKey = "" };
        var errors = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(options, new ValidationContext(options), errors, validateAllProperties: true));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(AssistantOptions.GeminiApiKey)));
    }

    [Theory]
    [InlineData("Local", "Local rule engine")]
    [InlineData("Gemini", "Gemini (")]
    public void The_provider_setting_picks_the_assistant(string provider, string expectedName)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Assistant:Provider"] = provider,
            ["Assistant:GeminiApiKey"] = "secret-key",
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<RuleBasedTicketAssistant>();
        services.AddOptions<AssistantOptions>().Bind(new ConfigurationBuilder().AddInMemoryCollection(settings).Build().GetSection("Assistant"));
        WealthPortal.Infrastructure.DependencyInjection.AddAssistant(services);

        var assistant = services.BuildServiceProvider().GetRequiredService<ITicketAssistant>();
        Assert.StartsWith(expectedName, assistant.Name);
    }

    private static GeminiTicketAssistant Assistant(FakeHttp http) =>
        new(new HttpClient(http) { BaseAddress = new Uri("https://gemini.test/") }, "gemini-test", "secret-key");

    private static string Reply(string text, string finishReason = "STOP") => JsonSerializer.Serialize(new
    {
        candidates = new[] { new { content = new { role = "model", parts = new[] { new { text } } }, finishReason } },
    });

    private sealed class FakeHttp(HttpStatusCode status, string reply) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            LastBody = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }
}
