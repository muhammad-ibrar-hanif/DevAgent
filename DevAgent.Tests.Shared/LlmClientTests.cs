using DevAgent.Shared.Configuration;
using DevAgent.Shared.Llm;
using Xunit;

namespace DevAgent.Tests.Shared;

/// <summary>
/// Unit tests for ILlmClient connectivity to LM Studio.
/// These tests verify OpenAI-compatible API endpoints.
/// </summary>
public class LlmClientTests
{
    [Fact]
    public void Constructor_WithValidOptions_CreatesClient()
    {
        // Arrange
        var options = new LlmOptions();

        // Act
        var client = new LlmClient(options);

        // Assert
        Assert.NotNull(client);
        Assert.Equal("http://localhost:1234/v1", client.BaseUrl);
    }

    [Fact]
    public void Constructor_WithNullOptions_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new LlmClient(null!));
    }

    [Fact]
    public async Task HealthCheckAsync_WhenLmStudioUnavailable_ReturnsFailed()
    {
        // Arrange - Use invalid port to simulate no connection
        var invalidOptions = new LlmOptions
        {
            BaseUrl = "http://localhost:9999/v1",
            ChatModel = "qwen2.5-coder-14b",
            EmbeddingModel = "text-embedding"
        };
        var client = new LlmClient(invalidOptions);

        // Act
        var result = await client.HealthCheckAsync();

        // Assert
        Assert.False(result.IsHealthy);
        Assert.NotNull(result.ErrorMessage);
        Assert.Empty(result.AvailableModels);
    }

    [Fact]
    public async Task HealthCheckAsync_MeasuresResponseTime()
    {
        // Arrange - Use invalid port to at least measure timeout
        var invalidOptions = new LlmOptions
        {
            BaseUrl = "http://localhost:9999/v1"
        };
        var client = new LlmClient(invalidOptions);

        // Act
        var result = await client.HealthCheckAsync();

        // Assert
        Assert.True(result.ResponseTime > TimeSpan.Zero);
    }

    [Fact]
    public async Task HealthCheckAsync_ReturnsBaseUrl()
    {
        // Arrange
        var options = new LlmOptions();
        var client = new LlmClient(options);

        // Act
        var result = await client.HealthCheckAsync();

        // Assert
        Assert.Equal(options.BaseUrl, result.BaseUrl);
    }
}
