namespace DevAgent.Shared.Configuration;

public sealed class LlmOptions
{
    public string BaseUrl { get; init; } = "http://localhost:1234/v1";
    public string ChatModel { get; init; } = "qwen2.5-coder-14b";
    public string EmbeddingModel { get; init; } = "text-embedding";
}
