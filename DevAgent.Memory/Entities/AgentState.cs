namespace DevAgent.Memory;

/// <summary>
/// Persists agent state and execution context.
/// </summary>
public class AgentState
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string TaskId { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string Context { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
