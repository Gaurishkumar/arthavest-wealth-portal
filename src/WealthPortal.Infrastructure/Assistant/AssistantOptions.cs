using System.ComponentModel.DataAnnotations;

namespace WealthPortal.Infrastructure.Assistant;

public sealed class AssistantOptions : IValidatableObject
{
    public const string Section = "Assistant";

    /// <summary>"Local" (rule engine), "Bedrock" (Claude on AWS) or "Gemini" (Google's API).</summary>
    [RegularExpression("^(Local|Bedrock|Gemini)$")] public string Provider { get; set; } = "Local";

    // Claude on Amazon Bedrock. No key: the server's IAM role gives access.
    public string AwsRegion { get; set; } = "us-east-1";
    public string Model { get; set; } = "anthropic.claude-opus-5-5";

    // Gemini. The key is a secret: user-secrets on a laptop, an environment variable on a server.
    public string GeminiApiKey { get; set; } = "";
    public string GeminiModel { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>Total time allowed for the AI before the rule engine answers instead.</summary>
    [Range(5, 120)] public int TimeoutSeconds { get; set; } = 45;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Provider == "Gemini" && string.IsNullOrWhiteSpace(GeminiApiKey))
            yield return new ValidationResult("Assistant:GeminiApiKey is required when Assistant:Provider is Gemini.", [nameof(GeminiApiKey)]);
    }
}
