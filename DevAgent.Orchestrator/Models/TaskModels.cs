namespace DevAgent.Orchestrator;

/// <summary>
/// Represents the status of an agent task throughout its lifecycle.
/// </summary>
public enum AgentTaskStatus
{
    /// <summary>Task is queued and waiting to be processed.</summary>
    Pending,

    /// <summary>Task is currently being processed by an agent.</summary>
    Running,

    /// <summary>Task completed successfully.</summary>
    Completed,

    /// <summary>Task failed with an error.</summary>
    Failed,

    /// <summary>Task was cancelled.</summary>
    Cancelled
}

/// <summary>
/// Represents the type of agent that will process a task.
/// </summary>
public enum AgentType
{
    /// <summary>Analyzes requirements and creates requirement specifications.</summary>
    Requirement,

    /// <summary>Models domain knowledge and business logic.</summary>
    Domain,

    /// <summary>Generates and refactors code.</summary>
    Code,

    /// <summary>Creates unit and integration tests.</summary>
    Test,

    /// <summary>Debugs issues and diagnoses problems.</summary>
    Debug,

    /// <summary>Reviews code quality and best practices.</summary>
    Review,

    /// <summary>Handles CI/CD, deployment, and DevOps tasks.</summary>
    DevOps
}

/// <summary>
/// Represents a task assigned to an agent within the orchestrator.
/// Persisted in SQL Server for state recovery and audit trails.
/// </summary>
public class AgentTask
{
    /// <summary>Gets or sets the unique task identifier (GUID).</summary>
    public string TaskId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the type of agent that will process this task.</summary>
    public AgentType AgentType { get; set; }

    /// <summary>Gets or sets the current status of the task.</summary>
    public AgentTaskStatus Status { get; set; } = AgentTaskStatus.Pending;

    /// <summary>Gets or sets the task input as JSON serialized string.</summary>
    public string Input { get; set; } = string.Empty;

    /// <summary>Gets or sets the task output as JSON serialized string (populated on completion).</summary>
    public string? Output { get; set; }

    /// <summary>Gets or sets the task creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets the task start timestamp (UTC, when Running status is set).</summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>Gets or sets the task completion timestamp (UTC, when Completed/Failed status is set).</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Gets or sets any error message if the task failed.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets or sets the error stack trace if the task failed.</summary>
    public string? ErrorStackTrace { get; set; }

    /// <summary>Gets or sets an optional parent task ID for hierarchical task decomposition.</summary>
    public string? ParentTaskId { get; set; }

    /// <summary>Gets or sets the deadline for task completion (UTC, optional).</summary>
    public DateTime? Deadline { get; set; }

    /// <summary>Gets or sets the retry count (incremented on failure and requeue).</summary>
    public int RetryCount { get; set; } = 0;

    /// <summary>Gets or sets the maximum number of retry attempts.</summary>
    public int MaxRetries { get; set; } = 3;
}

/// <summary>
/// Represents a historical record of an action taken during task execution.
/// Used for audit trails and task recovery.
/// </summary>
public class TaskHistory
{
    /// <summary>Gets or sets the unique history record identifier.</summary>
    public int HistoryId { get; set; }

    /// <summary>Gets or sets the associated task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the action taken (e.g., "Started", "Dispatched", "Completed", "Failed").</summary>
    public string ActionTaken { get; set; } = string.Empty;

    /// <summary>Gets or sets additional context or details about the action.</summary>
    public string? Details { get; set; }

    /// <summary>Gets or sets the reason WHY the action was taken (critical for reasoning).</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp of the action (UTC).</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets the status after this action was taken.</summary>
    public AgentTaskStatus StatusAfterAction { get; set; }
}
