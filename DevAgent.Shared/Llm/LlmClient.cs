using System.Diagnostics;
using System.Text.Json;
using DevAgent.Shared.Configuration;

namespace DevAgent.Shared.Llm;

/// <summary>
/// LM Studio HTTP client implementation.
/// Uses OpenAI-compatible API endpoints for local LLM access.
/// No cloud services or API keys required.
/// </summary>
public class LlmClient : ILlmClient
{
    private readonly HttpClient _httpClient;
    private readonly LlmOptions _options;

    public string BaseUrl => _options.BaseUrl;

    public LlmClient(LlmOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        
        // Create HttpClient with timeout for local LM Studio
        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(_options.BaseUrl),
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    /// <summary>
    /// Checks LM Studio connectivity and lists available models.
    /// Calls GET /v1/models endpoint (OpenAI-compatible).
    /// </summary>
    public async Task<HealthCheckResult> HealthCheckAsync()
    {
        var result = new HealthCheckResult
        {
            BaseUrl = _options.BaseUrl
        };

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await _httpClient.GetAsync($"{_options.BaseUrl}/models");
            stopwatch.Stop();
            result.ResponseTime = stopwatch.Elapsed;

            if (!response.IsSuccessStatusCode)
            {
                result.IsHealthy = false;
                result.ErrorMessage = $"LM Studio returned {response.StatusCode}";
                return result;
            }

            var jsonContent = await response.Content.ReadAsStringAsync();
            var modelsResponse = JsonSerializer.Deserialize<ModelsResponse>(jsonContent);

            if (modelsResponse?.Data != null)
            {
                result.IsHealthy = true;
                result.AvailableModels = modelsResponse.Data
                    .Select(m => m.Id)
                    .ToList();
            }
            else
            {
                result.IsHealthy = false;
                result.ErrorMessage = "Invalid models response format";
            }

            return result;
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            result.IsHealthy = false;
            result.ErrorMessage = $"Cannot reach LM Studio: {ex.Message}";
            result.ResponseTime = stopwatch.Elapsed;
            return result;
        }
        catch (TaskCanceledException ex)
        {
            stopwatch.Stop();
            result.IsHealthy = false;
            result.ErrorMessage = $"LM Studio request timed out after {_httpClient.Timeout.TotalSeconds}s: {ex.Message}";
            result.ResponseTime = stopwatch.Elapsed;
            return result;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            result.IsHealthy = false;
            result.ErrorMessage = $"Unexpected error: {ex.Message}";
            result.ResponseTime = stopwatch.Elapsed;
            return result;
        }
    }

    /// <summary>
    /// Sends a chat message to LM Studio.
    /// Uses OpenAI-compatible /v1/chat/completions endpoint.
    /// </summary>
    public async Task<string> SendChatMessageAsync(string systemPrompt, string userMessage)
    {
        var request = new ChatCompletionRequest
        {
            Model = _options.ChatModel,
            Messages = new[]
            {
                new ChatMessage { Role = "system", Content = systemPrompt },
                new ChatMessage { Role = "user", Content = userMessage }
            },
            Temperature = 0.7,
            MaxTokens = 500
        };

        var jsonRequest = JsonSerializer.Serialize(request);
        var content = new StringContent(jsonRequest, System.Text.Encoding.UTF8, "application/json");

        try
        {
            var response = await _httpClient.PostAsync($"{_options.BaseUrl}/chat/completions", content);
            response.EnsureSuccessStatusCode();

            var jsonResponse = await response.Content.ReadAsStringAsync();
            var completionResponse = JsonSerializer.Deserialize<ChatCompletionResponse>(jsonResponse);

            return completionResponse?.Choices?[0]?.Message?.Content ?? "No response";
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Chat request failed: {ex.Message}", ex);
        }
    }

    // OpenAI-compatible JSON models for API communication

    private class ModelsResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("data")]
        public List<Model> Data { get; set; } = new();
    }

    private class Model
    {
        [System.Text.Json.Serialization.JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("object")]
        public string Object { get; set; } = "model";
    }

    private class ChatCompletionRequest
    {
        [System.Text.Json.Serialization.JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("messages")]
        public ChatMessage[] Messages { get; set; } = Array.Empty<ChatMessage>();

        [System.Text.Json.Serialization.JsonPropertyName("temperature")]
        public double Temperature { get; set; } = 0.7;

        [System.Text.Json.Serialization.JsonPropertyName("max_tokens")]
        public int MaxTokens { get; set; } = 500;
    }

    private class ChatMessage
    {
        [System.Text.Json.Serialization.JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private class ChatCompletionResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("choices")]
        public Choice[] Choices { get; set; } = Array.Empty<Choice>();
    }

    private class Choice
    {
        [System.Text.Json.Serialization.JsonPropertyName("message")]
        public ChatMessage Message { get; set; } = new();
    }
}
