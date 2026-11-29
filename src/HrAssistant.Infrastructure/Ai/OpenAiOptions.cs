namespace HrAssistant.Infrastructure.Ai;

/// <summary>Bound from "OpenAi"; the key also falls back to the OPENAI_API_KEY environment variable (see DependencyInjection).</summary>
public class OpenAiOptions
{
    public const string SectionName = "OpenAi";
    public const string ApiKeyEnvironmentVariable = "OPENAI_API_KEY";

    public string? ApiKey { get; set; }
    public string ChatModel { get; set; } = "gpt-4.1-mini";
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public int EmbeddingDimensions { get; set; } = 1536;
    public int TimeoutSeconds { get; set; } = 60;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
