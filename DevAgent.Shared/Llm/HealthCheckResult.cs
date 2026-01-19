namespace DevAgent.Shared.Llm;

/// <summary>
/// Result of LM Studio health check with available models.
/// </summary>
public class HealthCheckResult
{
    public bool IsHealthy { get; set; }
    public string? BaseUrl { get; set; }
    public List<string> AvailableModels { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public TimeSpan ResponseTime { get; set; }
}
