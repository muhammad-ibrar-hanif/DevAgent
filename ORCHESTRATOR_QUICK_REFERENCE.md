# DevAgent.Orchestrator – Quick Reference Guide

## Quick Start

### 1. Register Services (Startup)
```csharp
services.AddDbContext<OrchestratorDbContext>(options =>
    options.UseSqlServer(OrchestratorDbContext.ConnectionString));

services.AddScoped<IOrchestratorService, OrchestratorService>();
services.AddScoped<ITaskPlanner, TaskPlanner>();
services.AddScoped<ITaskDispatcher, TaskDispatcher>();
services.AddScoped<IMcpIntegrationService, McpIntegrationService>();

// Initialize database
await orchestratorService.InitializeDatabaseAsync();
```

### 2. Create and Plan a Task
```csharp
// Create initial task
var input = new AgentTaskInput { Description = "Build REST API" };
var task = await orchestrator.CreateTaskAsync(AgentType.Requirement, input);

// Plan the work
var plan = await planner.PlanTaskAsync(task.Input);

// Create subtasks from plan
foreach (var plannedTask in plan)
{
    await orchestrator.CreateTaskAsync(
        plannedTask.Agent,
        new AgentTaskInput { Description = plannedTask.Description },
        parentTaskId: task.TaskId
    );
}
```

### 3. Execute Tasks
```csharp
var dispatcher = serviceProvider.GetRequiredService<ITaskDispatcher>();
var agents = new Dictionary<AgentType, IAgent>
{
    [AgentType.Code] = new CodeAgent(...),
    [AgentType.Test] = new TestAgent(...),
    // ... register all 7 agents
};

var pendingTasks = await orchestrator.GetTasksByStatusAsync(AgentTaskStatus.Pending);

foreach (var task in pendingTasks)
{
    try
    {
        var result = await dispatcher.DispatchAsync(orchestrator, task, agents);
        Console.WriteLine($"Task {task.TaskId}: {result.Status}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Task {task.TaskId} failed: {ex.Message}");
        
        // Retry
        var retry = await orchestrator.RetryTaskAsync(
            task.TaskId,
            $"Error: {ex.Message}");
    }
}
```

---

## Core Classes Reference

### TaskModels
```csharp
// Status enum
public enum AgentTaskStatus { Pending, Running, Completed, Failed, Cancelled }

// Agent type enum
public enum AgentType { Requirement, Domain, Code, Test, Debug, Review, DevOps }

// Main task record
public class AgentTask
{
    public string TaskId { get; set; }
    public AgentType AgentType { get; set; }
    public AgentTaskStatus Status { get; set; }
    public string Input { get; set; }           // JSON serialized
    public string? Output { get; set; }         // JSON serialized
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ErrorStackTrace { get; set; }
    public string? ParentTaskId { get; set; }   // For subtasks
    public DateTime? Deadline { get; set; }
    public int RetryCount { get; set; }
    public int MaxRetries { get; set; }
}

// Audit trail record
public class TaskHistory
{
    public int HistoryId { get; set; }
    public string TaskId { get; set; }
    public string ActionTaken { get; set; }
    public string? Details { get; set; }
    public string Reason { get; set; }          // WHY
    public DateTime Timestamp { get; set; }
    public AgentTaskStatus StatusAfterAction { get; set; }
}
```

---

## IOrchestratorService Methods

| Method | Purpose | Returns |
|--------|---------|---------|
| `CreateTaskAsync()` | Create new task | `AgentTask` |
| `GetTaskAsync(taskId)` | Retrieve single task | `AgentTask?` |
| `GetTasksByStatusAsync(status)` | Find tasks by status | `List<AgentTask>` |
| `DispatchTaskAsync(taskId, agent)` | Move to Running status | `AgentTask` |
| `GetTaskHistoryAsync(taskId)` | Get audit trail | `List<TaskHistory>` |
| `RecordActionAsync(...)` | Log action | `TaskHistory` |
| `RetryTaskAsync(taskId, reason)` | Retry failed task | `AgentTask?` |
| `CancelTaskAsync(taskId, reason)` | Cancel task | `AgentTask` |
| `GetStatisticsAsync()` | Get metrics | `Dictionary<string, object>` |
| `InitializeDatabaseAsync()` | Create schema | `Task` |

---

## Agent Interfaces Quick Reference

### IAgent (Base)
```csharp
public interface IAgent
{
    AgentType AgentType { get; }
    string AgentName { get; }
    Task<AgentTaskOutput> ExecuteAsync(string taskId, AgentTaskInput input, CancellationToken ct);
    bool CanHandle(AgentTaskInput input);
    TimeSpan EstimateExecutionTime(AgentTaskInput input);
}
```

### Specific Agents
| Agent | Key Methods |
|-------|------------|
| **IRequirementAgent** | `AnalyzeRequirementsAsync()` |
| **IDomainAgent** | `ModelDomainAsync()` |
| **ICodeAgent** | `GenerateCodeAsync()`, `RefactorCodeAsync()` |
| **ITestAgent** | `GenerateUnitTestsAsync()`, `GenerateIntegrationTestsAsync()` |
| **IDebugAgent** | `DiagnoseAsync()`, `AnalyzeFailureAsync()` |
| **IReviewAgent** | `ReviewCodeAsync()`, `ReviewRequirementsAsync()` |
| **IDevOpsAgent** | `BuildAsync()`, `DeployAsync()` |

---

## Semantic Kernel Skills

### 8 Available Skills
1. **AnalyzeRequirements** – Input: raw text → Output: JSON spec
2. **ModelDomain** – Input: requirements → Output: domain model JSON
3. **GenerateCode** – Input: spec + domain → Output: source code
4. **GenerateUnitTests** – Input: code → Output: test files
5. **DiagnoseError** – Input: error + trace → Output: diagnosis JSON
6. **ReviewCode** – Input: code → Output: review JSON
7. **BuildAndDeploy** – Input: project path → Output: deployment report
8. **DecomposeTask** – Input: description → Output: PlannedTask[] JSON

### Invoking Skills
```csharp
var skill = kernel.GetFunction("AgentOrchestrationSkills", "AnalyzeRequirements");
var result = await kernel.InvokeAsync(skill, new KernelArguments
{
    ["rawRequirements"] = "Build a REST API...",
    ["context"] = ""
});
var json = result.GetValue<string>();
```

---

## MCP Integration

### Model Selection
```csharp
var model = await mcpService.SelectModelAsync(
    agentType: AgentType.Code,
    taskComplexity: "high",
    requiredCapabilities: new List<string> { "code-generation" }
);
// Returns: ModelInfo { ModelId = "qwen2.5-coder-14b", ... }
```

### Tool Invocation
```csharp
var tools = await mcpService.GetAvailableToolsAsync("filesystem");
var result = await mcpService.CallToolAsync("file-read", inputJson);
```

---

## Task Input/Output

### AgentTaskInput
```csharp
public class AgentTaskInput
{
    public string Description { get; set; }
    public Dictionary<string, object> Parameters { get; set; }
}

// Example:
var input = new AgentTaskInput
{
    Description = "Generate user service",
    Parameters = new()
    {
        ["language"] = "C#",
        ["framework"] = ".NET 8",
        ["domain"] = domainModelJson
    }
};
```

### AgentTaskOutput
```csharp
public class AgentTaskOutput
{
    public string Result { get; set; }
    public Dictionary<string, object> Metadata { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}

// Example:
var output = new AgentTaskOutput
{
    Result = "Generated UserService.cs with CRUD operations",
    Success = true,
    Metadata = new() { ["linesOfCode"] = 250 }
};
```

---

## Common Patterns

### Pattern 1: Create and Dispatch Task
```csharp
var task = await orchestrator.CreateTaskAsync(AgentType.Code, input);
var dispatchedTask = await orchestrator.DispatchTaskAsync(task.TaskId, codeAgent);
var output = await codeAgent.ExecuteAsync(task.TaskId, parsedInput);
```

### Pattern 2: Handle Failure with Retry
```csharp
var task = await orchestrator.GetTaskAsync(taskId);

if (task.Status == AgentTaskStatus.Failed && task.RetryCount < task.MaxRetries)
{
    var retried = await orchestrator.RetryTaskAsync(
        taskId,
        $"Retrying: {task.ErrorMessage}");
    
    if (retried != null)
    {
        // Re-dispatch...
    }
}
```

### Pattern 3: Get Task Results
```csharp
var task = await orchestrator.GetTaskAsync(taskId);

if (task.Status == AgentTaskStatus.Completed)
{
    var output = JsonDocument.Parse(task.Output);
    // Process output
}
else if (task.Status == AgentTaskStatus.Failed)
{
    Console.WriteLine($"Error: {task.ErrorMessage}");
    // Handle failure
}
```

### Pattern 4: Monitor Progress
```csharp
var history = await orchestrator.GetTaskHistoryAsync(taskId);

foreach (var record in history)
{
    Console.WriteLine($"[{record.Timestamp:HH:mm:ss}] {record.ActionTaken}: {record.Reason}");
}
```

### Pattern 5: Query Memory for Context
```csharp
// Inside a skill or agent
var similarWork = await ragQueryService.QueryAsync(
    query: "REST API with Entity Framework",
    topK: 3,
    memoryType: MemoryType.ApplicationFlow
);

foreach (var result in similarWork)
{
    Console.WriteLine($"[{result.RelevanceScore:P}] {result.Content}");
}
```

---

## SQL Server Schema

### AgentTasks Table
```sql
CREATE TABLE [AgentTasks] (
    [TaskId] NVARCHAR(36) PRIMARY KEY,
    [AgentType] INT NOT NULL,
    [Status] INT NOT NULL,
    [Input] NVARCHAR(MAX) NOT NULL,
    [Output] NVARCHAR(MAX),
    [CreatedAt] DATETIME2 DEFAULT GETUTCDATE(),
    [StartedAt] DATETIME2,
    [CompletedAt] DATETIME2,
    [ErrorMessage] NVARCHAR(MAX),
    [ErrorStackTrace] NVARCHAR(MAX),
    [ParentTaskId] NVARCHAR(36),
    [Deadline] DATETIME2,
    [RetryCount] INT DEFAULT 0,
    [MaxRetries] INT DEFAULT 3
);

CREATE INDEX IX_AgentTask_Status ON AgentTasks([Status]);
CREATE INDEX IX_AgentTask_AgentType ON AgentTasks([AgentType]);
CREATE INDEX IX_AgentTask_CreatedAt ON AgentTasks([CreatedAt]);
```

### TaskHistory Table
```sql
CREATE TABLE [TaskHistories] (
    [HistoryId] BIGINT PRIMARY KEY IDENTITY(1,1),
    [TaskId] NVARCHAR(36) NOT NULL,
    [ActionTaken] NVARCHAR(256) NOT NULL,
    [Details] NVARCHAR(MAX),
    [Reason] NVARCHAR(MAX) NOT NULL,
    [Timestamp] DATETIME2 DEFAULT GETUTCDATE(),
    [StatusAfterAction] INT NOT NULL,
    FOREIGN KEY ([TaskId]) REFERENCES [AgentTasks]([TaskId]) ON DELETE CASCADE
);

CREATE INDEX IX_TaskHistory_TaskId ON TaskHistories([TaskId]);
CREATE INDEX IX_TaskHistory_Timestamp ON TaskHistories([Timestamp]);
```

---

## Testing

### Run Unit Tests
```bash
dotnet test DevAgent.Orchestrator.Tests
```

### Run Integration Tests Only
```bash
dotnet test DevAgent.Orchestrator.Tests --filter "Integration"
```

### Run Specific Test
```bash
dotnet test DevAgent.Orchestrator.Tests --filter "CreateTaskAsync_WithValidInput_CreatesTask"
```

---

## Troubleshooting

| Issue | Solution |
|-------|----------|
| "Task not found" | Verify TaskId exists in SQL Server, check database connection |
| "No agent available for type X" | Register agent in dispatcher's agents dictionary |
| "Timeout after 30 seconds" | Use `RetryTaskAsync()` or increase timeout in agent config |
| "Max retries exceeded" | Task cannot be retried; check error logs and diagnose root cause |
| "Dependency not found" | Plan validation should catch this; check PlannedTask.DependsOn |
| "LM Studio unreachable" | Verify LM Studio is running on localhost:8000 |

---

## Performance Tips

1. **Index Usage**: Queries filtered by Status, AgentType, CreatedAt are indexed
2. **Connection Pooling**: SQL Server handles connection pooling automatically
3. **Async/Await**: All I/O operations are async for non-blocking execution
4. **History Cleanup**: Periodically delete old TaskHistory records (retention policy)
5. **Batch Operations**: Dispatch multiple independent tasks concurrently
6. **Memory Caching**: Cache MCP model list with 1-hour TTL

---

## Useful SQL Queries

### Find Failed Tasks Needing Retry
```sql
SELECT * FROM AgentTasks 
WHERE Status = 3 AND RetryCount < MaxRetries
ORDER BY CreatedAt DESC;
```

### Task Execution Timeline
```sql
SELECT 
    TaskId,
    AgentType,
    CreatedAt,
    StartedAt,
    CompletedAt,
    DATEDIFF(SECOND, StartedAt, CompletedAt) AS DurationSeconds
FROM AgentTasks
WHERE CompletedAt IS NOT NULL
ORDER BY CompletedAt DESC;
```

### Audit Trail for Task
```sql
SELECT * FROM TaskHistories
WHERE TaskId = 'abc-123'
ORDER BY Timestamp ASC;
```

### Success Rate by Agent
```sql
SELECT 
    AgentType,
    COUNT(*) AS TotalTasks,
    SUM(CASE WHEN Status = 2 THEN 1 ELSE 0 END) AS CompletedTasks,
    CAST(SUM(CASE WHEN Status = 2 THEN 1 ELSE 0 END) AS FLOAT) / COUNT(*) AS SuccessRate
FROM AgentTasks
GROUP BY AgentType;
```

---

## Next Steps

1. Implement concrete agent classes (RequirementAgent, CodeAgent, etc.)
2. Wire OrchestratorService into VS Extension
3. Add real Semantic Kernel integration with LLM backend
4. Implement background task runner for automatic dispatch
5. Add webhook notifications for task completion
6. Build monitoring dashboard for task statistics

---

**Phase 3 Complete!** Ready for Phase 4 agent implementation.
