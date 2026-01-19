# Phase 4 – Model Context Protocol (MCP) Integration

## Overview

The **Model Context Protocol** (MCP) integration layer enables DevAgent to:
- **Dynamically select optimal models** based on task type, complexity, and requirements
- **Choose and invoke tools** appropriate for each task
- **Record decisions** in memory for learning and audit purposes
- **Handle failures** with fallback selections and retries
- **Work completely offline** with local LM Studio instance

---

## Architecture

```
┌──────────────────────────────────────────────────────┐
│  OrchestratorService (Phase 3)                      │
│  ├─ Create Task                                      │
│  ├─ Before Execute: Call MCP Selection               │
│  ├─ Dispatch to Agent with Model + Tools             │
│  └─ On Failure: Call MCP Failure Handler             │
└─────────────────┬──────────────────────────────────┘
                  │
┌─────────────────▼──────────────────────────────────┐
│  IMcpOrchestratorIntegration                       │
│  ├─ PrepareTaskExecution()                         │
│  ├─ HandleTaskFailure()                            │
│  └─ RecordDecision()                               │
└─────────────────┬──────────────────────────────────┘
                  │
┌─────────────────▼──────────────────────────────────┐
│  IMcpService (Core MCP Coordinator)                │
│  ├─ SelectModelAsync()                             │
│  ├─ SelectToolsAsync()                             │
│  ├─ InvokeToolAsync()                              │
│  └─ GetSelectionAsync() [Model + Tools]            │
└────┬──────────────────────────────────────────┬───┘
     │                                          │
     ▼                                          ▼
┌──────────────────────┐           ┌─────────────────────┐
│  IModelRegistry      │           │  IToolRegistry      │
│  ├─ GetAllModels()   │           │  ├─ GetAllTools()   │
│  ├─ SelectModel()    │           │  ├─ SelectTools()   │
│  └─ Register...()    │           │  └─ InvokeToolAsync│
└──────────────────────┘           └─────────────────────┘
     │                                          │
     ▼                                          ▼
┌──────────────────────┐           ┌─────────────────────┐
│  ModelRegistry       │           │  ToolRegistry       │
│  ├─ Qwen 14B (main) │           │  ├─ MSBuild          │
│  ├─ Qwen 14B        │           │  ├─ DotNetTest       │
│  │  (reasoning)      │           │  ├─ StaticAnalysis   │
│  └─ Qwen 14B        │           │  ├─ MemoryQuery      │
│     (analysis)       │           │  └─ Git              │
└──────────────────────┘           └─────────────────────┘
                                           │
                                           ▼
                                    ┌──────────────────┐
                                    │  Tool Handlers   │
                                    │  (Execution)     │
                                    └──────────────────┘
```

---

## Core Components

### 1. Models (MCP/Models/McpModels.cs)

#### **ModelInfo**
Represents an available AI model for selection.
```csharp
public class ModelInfo
{
    public string ModelId { get; set; }                    // "qwen2.5-coder-14b"
    public string Name { get; set; }                       // "Qwen 2.5 Coder 14B"
    public string Purpose { get; set; }                    // "code-generation", "debugging", "review"
    public int ContextWindowTokens { get; set; }           // 32768
    public float RecommendedTemperature { get; set; }      // 0.5, 0.3, 0.2
    public int RecommendedMaxTokens { get; set; }          // 4096, 2048
    public bool SupportsToolUse { get; set; }              // true/false
    public bool IsAvailable { get; set; }                  // Is it loaded in LM Studio?
    public string EndpointUrl { get; set; }                // http://localhost:1234/v1
}
```

#### **ToolInfo**
Represents an executable tool available to agents.
```csharp
public class ToolInfo
{
    public string ToolId { get; set; }                     // "msbuild", "dotnet-test", etc.
    public string Name { get; set; }
    public string Description { get; set; }
    public string Category { get; set; }                   // "build", "test", "analysis", "memory", "vcs"
    public string InputSchema { get; set; }                // JSON schema for parameters
    public string OutputSchema { get; set; }               // JSON schema for results
    public bool IsAvailable { get; set; }
    public int TimeoutSeconds { get; set; }                // Execution timeout
}
```

#### **ModelDecision & ToolDecision**
Persisted decisions for audit trail and learning.
```csharp
public class ModelDecision
{
    public string DecisionId { get; set; }                 // Unique ID
    public string TaskId { get; set; }                     // Reference to orchestrator task
    public string AgentName { get; set; }                  // "code", "test", "debug", etc.
    public string ModelSelected { get; set; }              // Model that was chosen
    public string Reason { get; set; }                     // WHY this model
    public string TaskComplexity { get; set; }             // "low", "medium", "high"
    public DateTime Timestamp { get; set; }
}
```

#### **TaskContext**
Input for MCP selection decisions.
```csharp
public class TaskContext
{
    public string TaskId { get; set; }
    public string AgentType { get; set; }                  // "code", "test", "debug", etc.
    public string TaskDescription { get; set; }
    public string Complexity { get; set; }                 // "low", "medium", "high"
    public List<string> RequiredCapabilities { get; set; } // ["code-generation", "tool-use"]
    public List<string> PriorFailures { get; set; }        // Models that failed before
    public string? MemoryContext { get; set; }             // Context from DevAgent.Memory
    public DateTime? Deadline { get; set; }
}
```

#### **McpSelectionResult**
Complete result of MCP selection decision.
```csharp
public class McpSelectionResult
{
    public ModelInfo? SelectedModel { get; set; }
    public string ModelSelectionReason { get; set; }
    public List<ToolInfo> SelectedTools { get; set; }
    public Dictionary<string, string> ToolSelectionReasons { get; set; }
    public bool IsValid { get; set; }
    public List<string> ValidationErrors { get; set; }
}
```

---

### 2. Model Registry (MCP/Registries/ModelRegistry.cs)

**Purpose**: Maintains available models and selects optimal ones based on task context.

#### **Default Models**

| ModelId | Name | Purpose | Context | Temp | Tokens |
|---------|------|---------|---------|------|--------|
| qwen2.5-coder-14b | Qwen 2.5 Coder 14B | code-generation | 32K | 0.5 | 4096 |
| qwen2.5-coder-14b-reasoning | Qwen (Reasoning) | debugging | 32K | 0.3 | 4096 |
| qwen2.5-coder-14b-analysis | Qwen (Analysis) | review | 32K | 0.2 | 2048 |

#### **Selection Algorithm**

```csharp
float score = 50;  // Base score

// Purpose match: +30
if (model.Purpose == context.AgentType) score += 30;

// Context window suitability
if (context.Complexity == "high" && model.ContextWindow >= 32768) score += 20;
else if (context.Complexity == "medium" && model.ContextWindow >= 16384) score += 15;

// Tool use requirement: +10
if (context.RequiredCapabilities.Contains("tool-use") && model.SupportsToolUse) score += 10;

// Penalty for prior failures: -25
if (context.PriorFailures.Contains(model.ModelId)) score -= 25;

return Math.Max(0, score);
```

#### **Interface**

```csharp
public interface IModelRegistry
{
    List<ModelInfo> GetAllModels();
    ModelInfo? SelectModel(TaskContext context);
    void RegisterModel(ModelInfo model);
    List<(ModelInfo Model, float Score)> GetModelCandidates(TaskContext context);
}
```

---

### 3. Tool Registry (MCP/Registries/ToolRegistry.cs)

**Purpose**: Manages available tools and invokes them with proper handlers.

#### **Default Tools** (5)

| ToolId | Category | Purpose | Timeout |
|--------|----------|---------|---------|
| msbuild | build | Compile .NET projects | 600s |
| dotnet-test | test | Run unit tests | 300s |
| static-analysis | analysis | Analyze code quality | 120s |
| memory-query | memory | Query DevAgent memory | 30s |
| git | vcs | Git operations (local only) | 60s |

#### **Tool Selection Rules**

```csharp
switch (context.AgentType.ToLower())
{
    case "code": return { build, analysis, memory };
    case "test": return { test, build, memory };
    case "debug": return { analysis, memory };
    case "review": return { analysis, memory };
    case "devops": return { build, vcs, memory };
    default: return { memory };
}
```

#### **Tool Execution**

Each tool has a registered async handler:
```csharp
Func<ToolInvocationRequest, CancellationToken, Task<ToolInvocationResult>> handler;

// Example: MSBuild
handlers["msbuild"] = async (request, ct) =>
{
    var input = JsonDocument.Parse(request.InputJson);
    var projectPath = input.RootElement.GetProperty("projectPath").GetString();
    
    var process = Process.Start(new ProcessStartInfo
    {
        FileName = "dotnet",
        Arguments = $"build \"{projectPath}\" -c Debug"
    });
    
    await process.WaitForExitAsync(ct);
    
    return new ToolInvocationResult
    {
        Success = process.ExitCode == 0,
        OutputJson = JsonSerializer.Serialize(new { ... }),
        ExecutionTimeMs = stopwatch.ElapsedMilliseconds
    };
};
```

#### **Interface**

```csharp
public interface IToolRegistry
{
    List<ToolInfo> GetAllTools();
    List<ToolInfo> GetToolsByCategory(string category);
    List<ToolInfo> SelectTools(TaskContext context);
    Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest request, CancellationToken ct);
    void RegisterTool(ToolInfo tool);
}
```

---

### 4. MCP Service (MCP/Services/McpService.cs)

**Main coordinator** that orchestrates model/tool selection and execution.

#### **Interface Methods**

```csharp
public interface IMcpService
{
    // Model selection
    Task<ModelDecision> SelectModelAsync(TaskContext context, CancellationToken ct);
    
    // Tool selection
    Task<List<ToolDecision>> SelectToolsAsync(TaskContext context, CancellationToken ct);
    
    // Tool invocation
    Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest toolRequest, CancellationToken ct);
    
    // Complete selection (model + tools)
    Task<McpSelectionResult> GetSelectionAsync(TaskContext context, CancellationToken ct);
    
    // Introspection
    List<ModelInfo> GetAvailableModels();
    List<ToolInfo> GetAvailableTools();
    List<ToolInfo> GetToolsByCategory(string category);
    
    // Health check
    Task<Dictionary<string, object>> GetHealthAsync(CancellationToken ct);
}
```

#### **Key Features**

- **Decision Recording**: Persists selections to `DecisionMemory`
- **Tool Invocation**: Calls registered handlers with proper error handling
- **Timeout Enforcement**: Respects tool timeout constraints
- **Local-Only**: No cloud APIs, uses LM Studio at `http://localhost:1234/v1`

---

### 5. Orchestrator Integration (MCP/Services/McpOrchestratorIntegration.cs)

**Bridges MCP and the Orchestrator** for seamless integration.

#### **Interface**

```csharp
public interface IMcpOrchestratorIntegration
{
    // Before executing a task, prepare with MCP
    Task<McpSelectionResult> PrepareTaskExecutionAsync(
        string taskId,
        string agentType,
        string taskDescription,
        string complexity = "medium",
        CancellationToken ct = default);
    
    // On task failure, get alternative selections
    Task<McpSelectionResult?> HandleTaskFailureAsync(
        string taskId,
        string agentType,
        string errorMessage,
        McpSelectionResult priorSelection,
        CancellationToken ct = default);
    
    // After execution, record outcome to memory
    Task RecordDecisionAsync(
        string taskId,
        McpSelectionResult selection,
        bool success,
        long executionTimeMs,
        CancellationToken ct = default);
}
```

#### **Workflow Example**

```csharp
// 1. Prepare task execution
var selection = await mcpIntegration.PrepareTaskExecutionAsync(
    taskId: "task-123",
    agentType: "code",
    taskDescription: "Generate user service",
    complexity: "high");

// Result:
// - Model: qwen2.5-coder-14b (RecommendedTemp: 0.5, MaxTokens: 4096)
// - Tools: [MSBuild, StaticAnalysis, MemoryQuery]

// 2. Agent executes with model + tools
var agentOutput = await codeAgent.ExecuteAsync(
    taskId: selection.SelectedModel.ModelId,
    tools: selection.SelectedTools);

// 3. If successful, record decision
await mcpIntegration.RecordDecisionAsync(
    taskId: "task-123",
    selection: selection,
    success: true,
    executionTimeMs: 5000);

// 4. If failed, try alternatives
if (!success)
{
    var alternative = await mcpIntegration.HandleTaskFailureAsync(
        taskId: "task-123",
        agentType: "code",
        errorMessage: "Timeout",
        priorSelection: selection);
    
    if (alternative != null)
    {
        // Retry with different model/tools
    }
}
```

---

## How Model Selection Works

### Example 1: Code Generation Task

```csharp
var context = new TaskContext
{
    TaskId = "task-123",
    AgentType = "code",
    TaskDescription = "Generate user service with Entity Framework",
    Complexity = "high",
    RequiredCapabilities = new() { "code-generation", "tool-use", "long-context" },
    PriorFailures = new()  // None yet
};

var decision = await mcpService.SelectModelAsync(context);

// Result:
// ModelSelected: qwen2.5-coder-14b
// Reason: "purpose matches code; large context window suitable for high complexity"
// RecommendedTemperature: 0.5
// RecommendedMaxTokens: 4096
```

### Example 2: Debugging Task with Prior Failure

```csharp
var context = new TaskContext
{
    TaskId = "task-124",
    AgentType = "debug",
    Complexity = "high",
    RequiredCapabilities = new() { "reasoning", "analysis", "tool-use" },
    PriorFailures = new() { "qwen2.5-coder-14b" }  // Previous model failed
};

var candidates = registry.GetModelCandidates(context);
// Candidate 1: qwen2.5-coder-14b-reasoning (Score: 75)
// Candidate 2: qwen2.5-coder-14b-analysis (Score: 45)  // Penalized, was in failures

var decision = await mcpService.SelectModelAsync(context);
// ModelSelected: qwen2.5-coder-14b-reasoning (different temperature settings)
```

---

## How Tool Selection Works

### Example: Test Agent

```csharp
var context = new TaskContext
{
    TaskId = "task-125",
    AgentType = "test"
};

var tools = toolRegistry.SelectTools(context);

// Result tools:
// 1. dotnet-test (Category: test)
// 2. msbuild (Category: build) - needed before testing
// 3. memory-query (Category: memory) - for context
```

### Tool Invocation

```csharp
var request = new ToolInvocationRequest
{
    ToolId = "dotnet-test",
    InputJson = JsonSerializer.Serialize(new
    {
        projectPath = "MyProject.Tests.csproj",
        verbosity = "minimal"
    })
};

var result = await mcpService.InvokeToolAsync(request);

// Result:
// Success: true
// OutputJson: { "passed": 45, "failed": 0, "skipped": 2 }
// ExecutionTimeMs: 3500
```

---

## Integration with Orchestrator

### Modified Task Execution Flow

```
OrchestratorService.DispatchTaskAsync()
    ↓
[NEW] IMcpOrchestratorIntegration.PrepareTaskExecutionAsync()
    ├─ Call MCP to select model for this agent/task
    ├─ Call MCP to select tools
    ├─ Record decision in DecisionMemory
    └─ Return McpSelectionResult with model + tools
    ↓
Pass model + tools context to IAgent.ExecuteAsync()
    ↓
Agent executes with optimal model parameters and tools
    ↓
If failed:
    └─> [NEW] IMcpOrchestratorIntegration.HandleTaskFailureAsync()
        ├─ Create alternative context (mark prior as failed)
        ├─ Get alternative model/tools
        ├─ Record failure in FailureMemory
        └─ Allow retry with new selection
    ↓
If successful:
    └─> [NEW] IMcpOrchestratorIntegration.RecordDecisionAsync()
        ├─ Save model decision to DecisionMemory
        ├─ Save tool decisions to DecisionMemory
        └─ Record execution metrics
```

---

## Failure Handling & Recovery

### Scenario: Code Generation Timeout

```csharp
// Initial attempt
var selection1 = new McpSelectionResult
{
    SelectedModel = new() { ModelId = "qwen2.5-coder-14b", RecommendedMaxTokens = 4096 }
};

// Task fails with timeout
// MCP is notified of failure
var selection2 = await mcpIntegration.HandleTaskFailureAsync(
    taskId: "task-126",
    agentType: "code",
    errorMessage: "Max tokens exceeded (timeout)",
    priorSelection: selection1);

// HandleTaskFailure creates context with:
// - PriorFailures: ["qwen2.5-coder-14b"]
// - Complexity: "high" (escalated from "medium")
// - New reason for selection

// Result: Same model selected (only one available)
// But next attempt might use different parameters

// After 3 retries, task marked Failed permanently
```

### Fallback Chain

1. **Primary**: `qwen2.5-coder-14b` (default)
2. **Fallback 1**: `qwen2.5-coder-14b-reasoning` (if primary failed)
3. **Fallback 2**: `qwen2.5-coder-14b-analysis` (if reasoning failed)
4. **Exhausted**: Mark task Failed, record in FailureMemory

---

## Persistence & Memory Integration

### Recorded Decisions

All MCP decisions are persisted to **DevAgent.Memory**:

```csharp
// Model decision saved as DecisionMemory
var memory = new DecisionMemory
{
    Content = "Model qwen2.5-coder-14b selected for code task",
    Reason = "Code generation purpose, high complexity, 32K context",
    ReferenceId = "task-126"
};

// Tool decisions saved similarly
// Failures saved as FailureMemory with resolution suggestions
```

### Querying Past Decisions

```csharp
// Future tasks can learn from past decisions
var results = await ragQueryService.QueryAsync(
    "Code generation with high complexity",
    topK: 3,
    MemoryType.Decision);

// Returns: Similar past decisions with relevance scores
// Used to inform future model selection
```

---

## Testing

### Unit Tests (DevAgent.Mcp.Tests/McpServiceTests.cs)

- **ModelRegistryTests** (5 tests)
  - Default model initialization
  - Model registration
  - Model selection for different agents
  - Prior failure avoidance
  - Ranking and scoring

- **ToolRegistryTests** (6 tests)
  - Default tool initialization
  - Tool filtering by category
  - Agent-specific tool selection
  - Tool invocation success/failure
  - Handler execution

- **McpServiceTests** (5 tests)
  - Model decision generation
  - Tool decision generation
  - Complete selection result
  - Health check
  - Memory integration

**All tests passing ✅**

---

## Configuration & Dependency Injection

### Registration

```csharp
services.AddMcpServices();

// Or with custom configuration:
services.AddMcpServices(registry =>
{
    registry.RegisterModel(new ModelInfo
    {
        ModelId = "custom-model",
        Name = "Custom LLM",
        Purpose = "code-generation",
        IsAvailable = true
    });
});
```

### Usage in Orchestrator

```csharp
public class OrchestratorService
{
    private readonly IMcpOrchestratorIntegration _mcpIntegration;

    public async Task<AgentTask> DispatchTaskAsync(...)
    {
        // 1. Prepare execution with MCP
        var mcpSelection = await _mcpIntegration.PrepareTaskExecutionAsync(
            task.TaskId,
            agentType.ToString(),
            task.Description);

        // 2. Pass model/tools to agent
        var output = await agent.ExecuteAsync(
            task.TaskId,
            input,
            mcpSelection);

        // 3. Record outcome
        await _mcpIntegration.RecordDecisionAsync(
            task.TaskId,
            mcpSelection,
            success: output.Success,
            executionTime: (long)(DateTime.UtcNow - startTime).TotalMilliseconds);

        return task;
    }
}
```

---

## Constraints & Guarantees

✅ **Fully Local** – No cloud APIs, uses LM Studio only
✅ **Deterministic** – Same context always produces same model selection
✅ **Offline** – Works without internet connection
✅ **Thread-Safe** – Concurrent selection requests handled safely
✅ **Logged** – All decisions logged and auditable
✅ **Recoverable** – Failures recorded for learning and retry

---

## Summary

**MCP Integration provides**:
1. **Smart Model Selection** – Choose optimal model based on task requirements
2. **Tool Management** – Select and invoke tools appropriate for tasks
3. **Decision Persistence** – Record all decisions in memory for learning
4. **Failure Recovery** – Intelligent retries with alternative selections
5. **Complete Auditability** – Full trace of why decisions were made
6. **Offline Operation** – Local-only, no cloud dependencies

**Result**: DevAgent can now automatically select the best model and tools for every task, with complete transparency and recovery from failures.
