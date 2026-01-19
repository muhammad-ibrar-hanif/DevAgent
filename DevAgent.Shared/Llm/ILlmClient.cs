namespace DevAgent.Shared.Llm;

/// <summary>
/// Client for LM Studio OpenAI-compatible API.
/// Handles connectivity checks and model discovery.
/// </summary>
public interface ILlmClient
{
    /// <summary>
    /// Checks connectivity to LM Studio and lists available models.
    /// </summary>
    Task<HealthCheckResult> HealthCheckAsync();

    /// <summary>
    /// Gets the configured base URL for LM Studio.
    /// </summary>
    string BaseUrl { get; }

    /// <summary>
    /// Sends a chat completion request to LM Studio.
    /// </summary>
    Task<string> SendChatMessageAsync(string systemPrompt, string userMessage);
}
