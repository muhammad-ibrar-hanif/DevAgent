namespace DevAgent.Mcp;

/// <summary>
/// Represents information about an available AI model.
/// Models are selected based on task type and complexity.
/// </summary>
public class ModelInfo
{
    /// <summary>Gets or sets the unique model identifier.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>Gets or sets the display name of the model.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the model's primary purpose/capability.</summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>Gets or sets the model's context window size (tokens).</summary>
    public int ContextWindowTokens { get; set; }

    /// <summary>Gets or sets the recommended temperature (0-2) for this model.</summary>
    public float RecommendedTemperature { get; set; } = 0.7f;

    /// <summary>Gets or sets the recommended max tokens for output.</summary>
    public int RecommendedMaxTokens { get; set; } = 2048;

    /// <summary>Gets or sets whether this model supports tool use.</summary>
    public bool SupportsToolUse { get; set; }

    /// <summary>Gets or sets whether this model is available/loaded.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>Gets or sets the endpoint URL for this model.</summary>
    public string EndpointUrl { get; set; } = string.Empty;
}

/// <summary>
/// Represents an executable tool available to agents via MCP.
/// Tools can be file system operations, build tools, test runners, etc.
/// </summary>
public class ToolInfo
{
    /// <summary>Gets or sets the unique tool identifier.</summary>
    public string ToolId { get; set; } = string.Empty;

    /// <summary>Gets or sets the display name of the tool.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool category (e.g., "build", "test", "analysis").</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Gets or sets the JSON schema for tool input parameters.</summary>
    public string InputSchema { get; set; } = string.Empty;

    /// <summary>Gets or sets the JSON schema for tool output.</summary>
    public string OutputSchema { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the tool is available for invocation.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>Gets or sets the timeout in seconds for tool execution.</summary>
    public int TimeoutSeconds { get; set; } = 300;
}

/// <summary>
/// Represents a tool invocation request with input parameters.
/// </summary>
public class ToolInvocationRequest
{
    /// <summary>Gets or sets the tool identifier to invoke.</summary>
    public string ToolId { get; set; } = string.Empty;

    /// <summary>Gets or sets the input parameters as JSON.</summary>
    public string InputJson { get; set; } = string.Empty;

    /// <summary>Gets or sets optional execution context (e.g., working directory).</summary>
    public Dictionary<string, object> Context { get; set; } = new();
}

/// <summary>
/// Represents the result of a tool invocation.
/// </summary>
public class ToolInvocationResult
{
    /// <summary>Gets or sets whether the tool execution succeeded.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets the tool output as JSON.</summary>
    public string OutputJson { get; set; } = string.Empty;

    /// <summary>Gets or sets any error message if the tool failed.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets or sets the execution duration in milliseconds.</summary>
    public long ExecutionTimeMs { get; set; }

    /// <summary>Gets or sets any warning messages (non-fatal issues).</summary>
    public List<string> Warnings { get; set; } = new();
}

/// <summary>
/// Represents a decision made by MCP to select a specific model for a task.
/// Persisted for audit trail and learning.
/// </summary>
public class ModelDecision
{
    /// <summary>Gets or sets the unique decision identifier.</summary>
    public string DecisionId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the associated orchestrator task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the agent name that will use this model.</summary>
    public string AgentName { get; set; } = string.Empty;

    /// <summary>Gets or sets the selected model ID.</summary>
    public string ModelSelected { get; set; } = string.Empty;

    /// <summary>Gets or sets the reason for selecting this model.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets the task complexity (low, medium, high).</summary>
    public string TaskComplexity { get; set; } = string.Empty;

    /// <summary>Gets or sets the decision timestamp (UTC).</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets optional metadata about the decision.</summary>
    public string? Metadata { get; set; }
}

/// <summary>
/// Represents a decision made by MCP to select tools for a task.
/// </summary>
public class ToolDecision
{
    /// <summary>Gets or sets the unique decision identifier.</summary>
    public string DecisionId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the associated orchestrator task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool ID that was selected.</summary>
    public string ToolId { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool name.</summary>
    public string ToolName { get; set; } = string.Empty;

    /// <summary>Gets or sets the reason for selecting this tool.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets the decision timestamp (UTC).</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets whether the tool was actually invoked.</summary>
    public bool WasInvoked { get; set; }

    /// <summary>Gets or sets optional result from tool invocation.</summary>
    public string? InvocationResult { get; set; }
}

/// <summary>
/// Represents task context that influences MCP decisions.
/// </summary>
public class TaskContext
{
    /// <summary>Gets or sets the task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the agent type performing the task.</summary>
    public string AgentType { get; set; } = string.Empty;

    /// <summary>Gets or sets the task description.</summary>
    public string TaskDescription { get; set; } = string.Empty;

    /// <summary>Gets or sets the estimated task complexity.</summary>
    public string Complexity { get; set; } = "medium";

    /// <summary>Gets or sets required capabilities the model must have.</summary>
    public List<string> RequiredCapabilities { get; set; } = new();

    /// <summary>Gets or sets any prior failures that might influence tool/model selection.</summary>
    public List<string> PriorFailures { get; set; } = new();

    /// <summary>Gets or sets context from memory that's relevant to the task.</summary>
    public string? MemoryContext { get; set; }

    /// <summary>Gets or sets the deadline for task completion (if any).</summary>
    public DateTime? Deadline { get; set; }
}

/// <summary>
/// Represents the complete selection result from MCP.
/// </summary>
public class McpSelectionResult
{
    /// <summary>Gets or sets the selected model.</summary>
    public ModelInfo? SelectedModel { get; set; }

    /// <summary>Gets or sets the reason for model selection.</summary>
    public string ModelSelectionReason { get; set; } = string.Empty;

    /// <summary>Gets or sets the list of selected tools.</summary>
    public List<ToolInfo> SelectedTools { get; set; } = new();

    /// <summary>Gets or sets reasons for each tool selection.</summary>
    public Dictionary<string, string> ToolSelectionReasons { get; set; } = new();

    /// <summary>Gets or sets the timestamp of this selection decision.</summary>
    public DateTime SelectionTimestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets whether the selection was successful.</summary>
    public bool IsValid { get; set; }

    /// <summary>Gets or sets any validation errors.</summary>
    public List<string> ValidationErrors { get; set; } = new();
}
