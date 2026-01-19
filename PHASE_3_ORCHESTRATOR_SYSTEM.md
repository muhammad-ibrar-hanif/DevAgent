# DevAgent.Orchestrator – Phase 3 Implementation Guide

## Overview

The **DevAgent.Orchestrator** project is a sophisticated task coordination and orchestration system that manages the lifecycle of agent-based tasks across the DevAgent ecosystem. It integrates with Semantic Kernel for intelligent task decomposition, SQL Server for persistent state management, and MCP (Model Context Protocol) for model and tool selection.

**Key Goal**: Enable DevAgent to accept high-level requirements and automatically decompose, dispatch, and execute subtasks across 7 specialized agents (Requirement, Domain, Code, Test, Debug, Review, DevOps).

---

## Architecture Overview

### System Components

```
┌─────────────────────────────────────────────────────────────┐
│                  DevAgent.Orchestrator                       │
│                                                               │
│  ┌─────────────────────────────────────────────────────────┐│
│  │  OrchestratorService (IOrchestratorService)            ││
│  │  • Task CRUD operations                                ││
│  │  • Status tracking & lifecycle management              ││
│  │  • History audit trail                                 ││
│  │  • Retry & error handling                              ││
│  └─────────────────────────────────────────────────────────┘│
│          ▲                    ▲                    ▲         │
│          │                    │                    │         │
│  ┌───────┴──────┐  ┌──────────┴────────┐  ┌──────┴────────┐ │
│  │ TaskPlanner  │  │ TaskDispatcher    │  │ MCP Service  │ │
│  │ (ITaskPlanner)│  │ (ITaskDispatcher) │  │(IMcpIntegr.)│ │
│  │              │  │                  │  │              │ │
│  │Decompose     │  │Dispatch to Agent │  │Select Models │ │
│  │via Planner   │  │Execute & Track   │  │& Tools      │ │
│  │              │  │Status Changes    │  │              │ │
│  └──────────────┘  └──────────────────┘  └──────────────┘ │
│          ▲                    ▲                    ▲         │
│          └────────────────────┼────────────────────┘         │
│                               │                              │
│              ┌────────────────┴───────────────┐              │
│              │   Semantic Kernel Skills       │              │
│              │ (AgentOrchestrationSkills)     │              │
│              │                                │              │
│              │ • AnalyzeRequirements         │              │
│              │ • ModelDomain                  │              │
│              │ • GenerateCode                │              │
│              │ • GenerateUnitTests           │              │
│              │ • DiagnoseError               │              │
│              │ • ReviewCode                  │              │
│              │ • BuildAndDeploy              │              │
│              │ • DecomposeTask               │              │
│              └────────────────────────────────┘              │
│                               ▲                              │
│                               │                              │
│              ┌────────────────┴───────────────┐              │
│              │  SQL Server Express Persistence│              │
│              │  • AgentTasks Table            │              │
│              │  • TaskHistory Table           │              │
│              │  (OrchestratorDbContext)       │              │
│              └────────────────────────────────┘              │
│                               ▲                              │
│                               │                              │
│              ┌────────────────┴───────────────┐              │
│              │  Memory & MCP Integration      │              │
│              │  • RAG queries for context     │              │
│              │  • LM Studio model selection   │              │
│              │  • Tool execution via MCP      │              │
│              └────────────────────────────────┘              │
└─────────────────────────────────────────────────────────────┘
```

---

## Core Classes and Interfaces

### 1. Task Models (Models/TaskModels.cs)

#### **AgentTaskStatus Enum**
Defines the lifecycle states of a task:
- `Pending` – Task queued, waiting for dispatch
- `Running` – Task actively executing
- `Completed` – Task finished successfully
- `Failed` – Task encountered an error
- `Cancelled` – Task was cancelled by user/system

#### **AgentType Enum**
Specifies which agent handles a task:
- `Requirement` – Requirements analysis and specification
- `Domain` – Domain modeling and business logic
- `Code` – Code generation and refactoring
- `Test` – Test creation and quality assurance
- `Debug` – Error diagnosis and fixing
- `Review` – Code review and standards compliance
- `DevOps` – Build, deploy, and CI/CD orchestration

#### **AgentTask Class**
Represents a single task assigned to an agent:

```csharp
public class AgentTask
{
    // Unique identifier for the task
    public string TaskId { get; set; }
    
    // Type of agent that will process this task
    public AgentType AgentType { get; set; }
    
    // Current status in lifecycle
    public AgentTaskStatus Status { get; set; }
    
    // Input as JSON (serialized AgentTaskInput)
    public string Input { get; set; }
    
    // Output as JSON (populated on completion)
    public string? Output { get; set; }
    
    // Timestamps for tracking
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }      // When moved to Running
    public DateTime? CompletedAt { get; set; }    // When moved to Completed/Failed
    
    // Error information
    public string? ErrorMessage { get; set; }
    public string? ErrorStackTrace { get; set; }
    
    // Task hierarchy support
    public string? ParentTaskId { get; set; }      // For subtasks
    
    // Deadline for execution
    public DateTime? Deadline { get; set; }
    
    // Retry logic
    public int RetryCount { get; set; }            // Current attempts
    public int MaxRetries { get; set; } = 3;       // Max allowed attempts
}
```

**Key Features**:
- Append-only task data (created once, updated for status/output)
- Thread-safe persistence in SQL Server
- Hierarchical task support via ParentTaskId
- Automatic retry tracking with configurable limits

#### **TaskHistory Class**
Provides an immutable audit trail of all task actions:

```csharp
public class TaskHistory
{
    public int HistoryId { get; set; }           // Auto-incrementing
    public string TaskId { get; set; }           // Reference to AgentTask
    public string ActionTaken { get; set; }      // e.g., "Created", "Dispatched", "Completed"
    public string? Details { get; set; }         // Additional context
    public string Reason { get; set; }           // WHY the action occurred (critical!)
    public DateTime Timestamp { get; set; }      // UTC timestamp
    public AgentTaskStatus StatusAfterAction { get; set; }  // State after this action
}
```

**Purpose**: Enable complete audit trails, error investigation, and deterministic replay of task execution.

---

### 2. Agent Interfaces (Agents/AgentInterfaces.cs)

#### **IAgent Interface**
Base interface all agents implement:

```csharp
public interface IAgent
{
    AgentType AgentType { get; }
    string AgentName { get; }
    
    // Execute the task
    Task<AgentTaskOutput> ExecuteAsync(
        string taskId,
        AgentTaskInput input,
        CancellationToken cancellationToken = default);
    
    // Validate task applicability
    bool CanHandle(AgentTaskInput input);
    
    // Estimate execution time for scheduling
    TimeSpan EstimateExecutionTime(AgentTaskInput input);
}
```

#### **Specific Agent Interfaces**

Each agent exposes specialized methods:

**IRequirementAgent**
```csharp
Task<string> AnalyzeRequirementsAsync(
    string rawRequirements,
    string? context = null,
    CancellationToken cancellationToken = default);
```
Transforms raw user requirements into structured specifications.

**IDomainAgent**
```csharp
Task<string> ModelDomainAsync(
    string requirements,
    string? existingDomain = null,
    CancellationToken cancellationToken = default);
```
Creates domain entities, relationships, and business rules.

**ICodeAgent**
```csharp
Task<string> GenerateCodeAsync(
    string requirements,
    string domainModel,
    string language = "C#",
    CancellationToken cancellationToken = default);

Task<string> RefactorCodeAsync(
    string sourceCode,
    string refactoringGoal,
    CancellationToken cancellationToken = default);
```
Generates and improves code implementations.

**ITestAgent**
```csharp
Task<string> GenerateUnitTestsAsync(
    string sourceCode,
    string testFramework = "xunit",
    CancellationToken cancellationToken = default);

Task<string> GenerateIntegrationTestsAsync(
    string sourceCode,
    string integrationScenarios,
    string testFramework = "xunit",
    CancellationToken cancellationToken = default);
```
Creates comprehensive test coverage.

**IDebugAgent**
```csharp
Task<string> DiagnoseAsync(
    string errorMessage,
    string stackTrace,
    string? sourceCode = null,
    CancellationToken cancellationToken = default);

Task<string> AnalyzeFailureAsync(
    string failureDescription,
    string logs,
    CancellationToken cancellationToken = default);
```
Investigates failures and proposes fixes.

**IReviewAgent**
```csharp
Task<string> ReviewCodeAsync(
    string sourceCode,
    string? standards = null,
    CancellationToken cancellationToken = default);

Task<string> ReviewRequirementsAsync(
    string requirements,
    CancellationToken cancellationToken = default);
```
Ensures quality and standards compliance.

**IDevOpsAgent**
```csharp
Task<string> BuildAsync(
    string projectPath,
    string buildConfiguration = "Debug",
    CancellationToken cancellationToken = default);

Task<string> DeployAsync(
    string artifactPath,
    string targetEnvironment,
    string? deploymentConfig = null,
    CancellationToken cancellationToken = default);
```
Orchestrates build, test, and deployment pipelines.

---

### 3. OrchestratorService (Services/OrchestratorService.cs)

The **central coordinator** managing task lifecycle and persistence.

#### **IOrchestratorService Interface**

**Task Creation & Retrieval**
```csharp
Task<AgentTask> CreateTaskAsync(
    AgentType agentType,
    AgentTaskInput input,
    string? parentTaskId = null,
    DateTime? deadline = null,
    CancellationToken cancellationToken = default);

Task<AgentTask?> GetTaskAsync(string taskId, CancellationToken cancellationToken = default);

Task<List<AgentTask>> GetTasksByStatusAsync(
    AgentTaskStatus status,
    AgentType? agentType = null,
    int limit = 100,
    CancellationToken cancellationToken = default);
```

**Task Dispatch & Execution**
```csharp
Task<AgentTask> DispatchTaskAsync(
    string taskId,
    IAgent agent,
    CancellationToken cancellationToken = default);
```
Moves task to `Running` state and prepares for agent execution.

**History & Audit**
```csharp
Task<List<TaskHistory>> GetTaskHistoryAsync(string taskId, CancellationToken cancellationToken = default);

Task<TaskHistory> RecordActionAsync(
    string taskId,
    string actionTaken,
    AgentTaskStatus status,
    string reason,
    string? details = null,
    CancellationToken cancellationToken = default);
```

**Failure Handling**
```csharp
Task<AgentTask?> RetryTaskAsync(
    string taskId,
    string reason,
    CancellationToken cancellationToken = default);

Task<AgentTask> CancelTaskAsync(
    string taskId,
    string reason,
    CancellationToken cancellationToken = default);
```

**Statistics & Monitoring**
```csharp
Task<Dictionary<string, object>> GetStatisticsAsync(
    AgentType? agentType = null,
    CancellationToken cancellationToken = default);
```
Returns counts, success rates, and average execution times.

#### **Implementation Details**

**Thread Safety**: Uses lock statement for atomic CRUD operations to prevent race conditions.

**Example: Create and Dispatch a Task**
```csharp
// Create
var input = new AgentTaskInput { Description = "Generate user service" };
var task = await orchestrator.CreateTaskAsync(AgentType.Code, input);

// Dispatch
var codeAgent = new CodeAgent(mcpService, memoryRepo, logger);
var dispatchedTask = await orchestrator.DispatchTaskAsync(task.TaskId, codeAgent);

// Agent executes...
var output = await codeAgent.ExecuteAsync(task.TaskId, input);

// Completion recorded via dispatcher
```

---

### 4. Semantic Kernel Skills (Skills/AgentOrchestrationSkills.cs)

Skills are Semantic Kernel functions that encapsulate agent responsibilities. They integrate with memory (RAG) for context and use MCP to select models.

#### **8 Core Skills**

**1. AnalyzeRequirements**
```csharp
[KernelFunction("AnalyzeRequirements")]
public async Task<string> AnalyzeRequirementsSkill(
    string rawRequirements,
    string context = "")
```
- Queries memory for similar past requirements (RAG)
- Prompts LLM to structure requirements
- Returns JSON specification with functional/non-functional requirements, constraints, acceptance criteria

**2. ModelDomain**
```csharp
[KernelFunction("ModelDomain")]
public async Task<string> ModelDomainSkill(
    string requirements,
    string existingDomain = "")
```
- Analyzes requirements for domain entities
- Returns JSON with entities, relationships, constraints, invariants
- Reuses similar past domain models from memory

**3. GenerateCode**
```csharp
[KernelFunction("GenerateCode")]
public async Task<string> GenerateCodeSkill(
    string requirements,
    string domainModel,
    string language = "C#")
```
- Generates production-quality source code
- Includes domain classes, services, repositories
- Returns multi-file project with best practices

**4. GenerateUnitTests**
```csharp
[KernelFunction("GenerateUnitTests")]
public async Task<string> GenerateUnitTestsSkill(
    string sourceCode,
    string testFramework = "xunit")
```
- Creates comprehensive test coverage
- Happy path, negative cases, edge cases
- Uses xUnit, NUnit, or MSTest based on parameter

**5. DiagnoseError**
```csharp
[KernelFunction("DiagnoseError")]
public async Task<string> DiagnoseErrorSkill(
    string errorMessage,
    string stackTrace,
    string sourceCode = "")
```
- Analyzes error and proposes fix
- Returns root cause, impact, proposed fix, testing strategy, prevention measures
- Queries memory for similar failures

**6. ReviewCode**
```csharp
[KernelFunction("ReviewCode")]
public async Task<string> ReviewCodeSkill(
    string sourceCode,
    string standards = "")
```
- Reviews for quality, best practices, security
- Returns JSON with issues (severity levels), refactoring suggestions
- Checks SOLID principles, performance, security patterns

**7. BuildAndDeploy**
```csharp
[KernelFunction("BuildAndDeploy")]
public async Task<string> BuildAndDeploySkill(
    string projectPath,
    string buildConfiguration = "Release",
    string targetEnvironment = "staging")
```
- Orchestrates build, test, package, deploy
- Returns deployment report with status, test results, artifacts

**8. DecomposeTask (Primary Planning Skill)**
```csharp
[KernelFunction("DecomposeTask")]
public async Task<string> DecomposeTaskSkill(
    string taskDescription,
    string context = "")
```
- **Most important skill**: Breaks high-level task into subtasks
- Returns JSON array of `PlannedTask` objects
- Each task includes sequence, agent type, dependencies, complexity
- Used by `TaskPlanner` to create execution plans

**Common Pattern**:
```csharp
// Query memory for similar past work
var similarExamples = await _ragQueryService.QueryAsync(
    taskDescription, topK: 3, MemoryType.ApplicationFlow);

// Build prompt with context and examples
var prompt = $@"...
Similar past work:
{string.Join("\n", similarExamples.Select(e => e.Content))}
...";

// Return structured JSON result
var result = new { field1 = "value", field2 = "value" };
return JsonSerializer.Serialize(result);
```

---

### 5. MCP Integration Service (Services/McpIntegrationService.cs)

Interfaces with **Model Context Protocol** for dynamic model/tool selection from LM Studio and other providers.

#### **IMcpIntegrationService Interface**

**Model Selection**
```csharp
Task<List<ModelInfo>> GetAvailableModelsAsync(CancellationToken cancellationToken = default);

Task<ModelInfo?> SelectModelAsync(
    AgentType agentType,
    string taskComplexity,    // "low", "medium", "high"
    List<string>? requiredCapabilities = null,
    CancellationToken cancellationToken = default);

Task<string> InvokeModelAsync(
    string modelId,
    string prompt,
    Dictionary<string, object>? parameters = null,
    CancellationToken cancellationToken = default);
```

**Tool Management**
```csharp
Task<List<ToolInfo>> GetAvailableToolsAsync(
    string? toolCategory = null,
    CancellationToken cancellationToken = default);

Task<string> CallToolAsync(
    string toolId,
    string input,
    CancellationToken cancellationToken = default);
```

**Health Monitoring**
```csharp
Task<Dictionary<string, object>> CheckStatusAsync(CancellationToken cancellationToken = default);
```

#### **Model Selection Logic**

```csharp
// For Code/Review agents: prefer large models
if (agentType == AgentType.Code || agentType == AgentType.Review)
{
    if (taskComplexity == "high")
    {
        selected = AvailableModels
            .Where(m => m.Purpose.Contains("code") && m.ContextWindow >= 32768)
            .FirstOrDefault();
    }
}

// For Debug/Domain agents: prefer reasoning models
else if (agentType == AgentType.Debug || agentType == AgentType.Domain)
{
    selected = AvailableModels
        .Where(m => m.Purpose.Contains("reasoning"))
        .FirstOrDefault();
}
```

#### **Available Models** (from LM Studio)
- `qwen2.5-coder-14b` – Large code generation (32K context)
- `qwen2.5-coder-7b` – Faster code generation (32K context)
- `qwen2.5-32b` – Reasoning & analysis (32K context)

#### **Available Tools** (MCP Providers)
- `filesystem` – File read/write operations
- `shell` – Execute shell commands
- `memory` – Query DevAgent memory (RAG)

---

### 6. Task Planner (Services/TaskPlanner.cs)

Decomposes high-level requirements into a sequenced plan of agent tasks.

#### **ITaskPlanner Interface**

```csharp
Task<List<PlannedTask>> PlanTaskAsync(
    string taskDescription,
    string? context = null,
    CancellationToken cancellationToken = default);

List<string> ValidatePlan(List<PlannedTask> plan);
```

#### **PlannedTask Model**

```csharp
public class PlannedTask
{
    public int Sequence { get; set; }              // 1-based execution order
    public AgentType Agent { get; set; }           // Type of agent
    public string Description { get; set; }        // Task description
    public List<string> Prerequisites { get; set; } // What must be true before starting
    public List<int> DependsOn { get; set; }       // Sequence numbers it depends on
    public string Complexity { get; set; }         // "low", "medium", "high"
    public int EstimatedDurationSeconds { get; set; }
}
```

#### **Planning Workflow**

1. **Accept high-level description**: "Build a REST API with database for user management"
2. **Call DecomposeTask skill** with description + context from memory
3. **Parse JSON result** into `PlannedTask` objects
4. **Validate plan** for:
   - Contiguous sequence numbers (1, 2, 3, ...)
   - Valid dependencies (can't depend on non-existent tasks)
   - No cycles or backward dependencies
5. **Return ordered plan** ready for dispatch

**Example Plan Output**:
```
[
  {
    "sequence": 1,
    "agent": "Requirement",
    "description": "Analyze API requirements and create specification",
    "prerequisites": [],
    "depends_on": [],
    "complexity": "low"
  },
  {
    "sequence": 2,
    "agent": "Domain",
    "description": "Model User entity and database schema",
    "prerequisites": ["Requirements analyzed"],
    "depends_on": [1],
    "complexity": "medium"
  },
  {
    "sequence": 3,
    "agent": "Code",
    "description": "Generate REST API controllers and services",
    "prerequisites": ["Domain model defined"],
    "depends_on": [2],
    "complexity": "high"
  },
  ...
]
```

---

### 7. Task Dispatcher (Services/TaskPlanner.cs)

Routes tasks to agents and tracks execution.

#### **ITaskDispatcher Interface**

```csharp
Task<AgentTask> DispatchAsync(
    IOrchestratorService orchestratorService,
    AgentTask task,
    Dictionary<AgentType, IAgent> agents,
    CancellationToken cancellationToken = default);

Dictionary<string, object> GetDispatchStatistics();
```

#### **Dispatch Flow**

```
1. Validate agent exists for AgentType
   ↓
2. Call orchestrator.DispatchTaskAsync(taskId, agent)
   ↓
3. Parse AgentTaskInput from task.Input JSON
   ↓
4. Validate agent.CanHandle(input)
   ↓
5. Call agent.ExecuteAsync(taskId, input)
   ↓
6. Capture AgentTaskOutput (success, result, metadata, error)
   ↓
7. Update task:
   - Status → Completed or Failed
   - Output → JSON serialized result
   - ErrorMessage/StackTrace (if failed)
   ↓
8. Record action in TaskHistory
   ↓
9. Return updated task
```

#### **Dispatch Statistics**
```csharp
{
    "TotalDispatched": 150,
    "TotalSuccessful": 142,
    "TotalFailed": 8,
    "SuccessRate": 0.9467
}
```

---

### 8. Database Context (Persistence/OrchestratorDbContext.cs)

SQL Server persistence layer for orchestrator state.

#### **Tables**

**AgentTasks**
```
TaskId (PK, NVARCHAR(36))
AgentType (INT)
Status (INT)
Input (NVARCHAR(MAX))
Output (NVARCHAR(MAX))
CreatedAt (DATETIME2, default GETUTCDATE())
StartedAt (DATETIME2, nullable)
CompletedAt (DATETIME2, nullable)
ErrorMessage (NVARCHAR(MAX), nullable)
ErrorStackTrace (NVARCHAR(MAX), nullable)
ParentTaskId (NVARCHAR(36), nullable, FK)
Deadline (DATETIME2, nullable)
RetryCount (INT, default 0)
MaxRetries (INT, default 3)

Indices:
- IX_AgentTask_Status
- IX_AgentTask_AgentType
- IX_AgentTask_CreatedAt
- IX_AgentTask_ParentTaskId
- IX_AgentTask_Status_CreatedAt (composite)
```

**TaskHistory**
```
HistoryId (PK, BIGINT, auto-increment)
TaskId (FK → AgentTasks.TaskId, NVARCHAR(36))
ActionTaken (NVARCHAR(256))
Details (NVARCHAR(MAX), nullable)
Reason (NVARCHAR(MAX))
Timestamp (DATETIME2, default GETUTCDATE())
StatusAfterAction (INT)

Indices:
- IX_TaskHistory_TaskId
- IX_TaskHistory_Timestamp
- IX_TaskHistory_TaskId_Timestamp (composite)
```

#### **Connection String**
```
Server=.\SQLEXPRESS
Database=DevAgentOrchestrator
Trusted_Connection=True
TrustServerCertificate=True
```

#### **Database Initialization**
```csharp
// Called during application startup
await orchestratorService.InitializeDatabaseAsync();
// Creates schema automatically
```

---

## Task Lifecycle

### Complete Workflow Example

```
User: "Build a REST API for user management with tests and documentation"
        ↓
┌─────────────────────────────────────────────────────────┐
│ OrchestratorService.CreateTaskAsync(AgentType.Requirement)
│ → TaskId = "task-001"
│ → Status = Pending
│ → Input = { description: "..." }
└─────────────────────────────────────────────────────────┘
        ↓
┌─────────────────────────────────────────────────────────┐
│ TaskPlanner.PlanTaskAsync("Build a REST API...")
│ → Calls DecomposeTask skill
│ → Returns 6 PlannedTasks:
│   1. RequirementAgent: Analyze requirements
│   2. DomainAgent: Model User entity & DB
│   3. CodeAgent: Generate API code
│   4. TestAgent: Create unit & integration tests
│   5. ReviewAgent: Code quality review
│   6. DevOpsAgent: Build & deployment
└─────────────────────────────────────────────────────────┘
        ↓
┌─────────────────────────────────────────────────────────┐
│ For each PlannedTask (1-6):
│   • CreateTaskAsync(agentType, input, parentTaskId=001)
│   → TaskIds: task-002, task-003, task-004, task-005, task-006
│   → Status = Pending
│   → DependsOn relationships tracked in ParentTaskId
└─────────────────────────────────────────────────────────┘
        ↓
┌─────────────────────────────────────────────────────────┐
│ For each task (in dependency order):
│   
│   (1) RequirementAgent executes task-002
│       → Input: raw requirements
│       → Output: structured specification JSON
│       → Status → Completed
│       → Records in TaskHistory
│
│   (2) DomainAgent executes task-003
│       → Input: spec from task-002
│       → Output: domain model JSON
│       → Depends on task-002 completion
│
│   (3) CodeAgent executes task-004
│       → Input: requirements + domain model
│       → Output: generated C# files
│
│   (4) TestAgent executes task-005
│       → Input: generated code
│       → Output: xUnit test files
│
│   (5) ReviewAgent executes task-006
│       → Input: code + tests
│       → Output: review findings & recommendations
│
│   (6) DevOpsAgent executes task-007
│       → Input: all artifacts
│       → Output: build report, deployment link
└─────────────────────────────────────────────────────────┘
        ↓
┌─────────────────────────────────────────────────────────┐
│ Final State:
│ • All tasks Completed
│ • Full audit trail in TaskHistory
│ • Statistics: 100% success rate, 3.5 min avg execution
│ • Output accessible via GetTaskAsync(taskId).Output
└─────────────────────────────────────────────────────────┘
```

---

## Error Handling & Resilience

### Retry Strategy

```csharp
// If task fails:
if (task.Status == AgentTaskStatus.Failed && task.RetryCount < task.MaxRetries)
{
    // Retry up to MaxRetries times (default 3)
    var retriedTask = await orchestrator.RetryTaskAsync(
        taskId,
        reason: "Network timeout - retrying");
    
    // Returns updated task with:
    // - Status = Pending (ready to redispatch)
    // - RetryCount incremented
    // - ErrorMessage/StackTrace cleared
}
```

### Failure Recording

Each failure is recorded in TaskHistory with reason and context:
```
Action: "Failed"
Reason: "Agent timed out after 60 seconds"
Details: "Stack trace and partial output"
StatusAfterAction: Failed
Timestamp: 2024-01-15T14:32:15Z
```

### Task Cancellation

```csharp
// Cancel task at any time
var cancelledTask = await orchestrator.CancelTaskAsync(
    taskId,
    reason: "User requested cancellation");
```

---

## Integration with PHASE 2 Memory System

### Memory Usage in Skills

**Skills query memory for context**:
```csharp
// In AnalyzeRequirementsSkill:
var similarRequirements = await _ragQueryService.QueryAsync(
    rawRequirements,
    topK: 3,
    MemoryType.BusinessDomain);

// Returns 3 most relevant past requirements
// Uses vector embeddings for semantic search
```

### Decision Recording

After task completion, decisions are stored in DevAgent.Memory:
```csharp
var decisionMemory = new DecisionMemory
{
    Content = "Generated REST API following OpenAPI 3.0 spec",
    Reason = "API standardization requirement from task-002",
    ReferenceId = "task-004" // Link to orchestrator task
};

await memoryRepository.CreateAsync(decisionMemory);
```

---

## Testing Strategy

### Unit Tests (OrchestratorServiceTests.cs)
- ✓ Task creation with valid/invalid inputs
- ✓ Task retrieval and filtering
- ✓ Status transitions
- ✓ Retry logic with max retries limit
- ✓ Cancellation
- ✓ Statistics aggregation

### Integration Tests (OrchestratorIntegrationTests.cs)
- ✓ End-to-end workflows with SQL Server
- ✓ Multi-agent coordination with dependencies
- ✓ Failure/retry mechanisms
- ✓ Concurrent task creation
- ✓ Database persistence & recovery
- ✓ Complete audit trails
- ✓ Statistics accuracy

### Running Tests
```bash
dotnet test DevAgent.Orchestrator.Tests
```

---

## Deployment & Configuration

### Prerequisites
- .NET 8.0 SDK
- SQL Server Express (LocalDB)
- LM Studio running locally (for MCP model selection)

### Connection Strings

**Production** (OrchestratorDbContext.cs):
```csharp
private static readonly string _connectionString = 
    @"Server=.\SQLEXPRESS;Database=DevAgentOrchestrator;Trusted_Connection=True;TrustServerCertificate=True;";
```

**Customization**:
Edit `OrchestratorDbContext.cs` to modify server, database name, or authentication method.

### Initialization

During application startup:
```csharp
public async Task ConfigureServices(IServiceCollection services)
{
    // Register DbContext
    services.AddDbContext<OrchestratorDbContext>(options =>
        options.UseSqlServer(OrchestratorDbContext.ConnectionString));

    // Register services
    services.AddScoped<IOrchestratorService, OrchestratorService>();
    services.AddScoped<ITaskPlanner, TaskPlanner>();
    services.AddScoped<ITaskDispatcher, TaskDispatcher>();
    services.AddScoped<IMcpIntegrationService, McpIntegrationService>();

    // Register Semantic Kernel
    var kernel = new KernelBuilder()
        .WithAzureOpenAIChatCompletion(...)  // Or local LM Studio
        .Build();
    
    var skills = new AgentOrchestrationSkills(
        memoryRepository, ragService, logger, kernel);
    kernel.ImportSkills(skills, "AgentOrchestrationSkills");

    services.AddSingleton(kernel);
}

// Initialize database
public async Task InitializeAsync()
{
    var orchestrator = serviceProvider.GetRequiredService<IOrchestratorService>();
    await orchestrator.InitializeDatabaseAsync();
}
```

---

## Performance Considerations

1. **Database Indices**: Queries filtered by Status, AgentType, and CreatedAt are indexed for fast retrieval.

2. **Concurrent Dispatch**: Use thread-safe TaskDispatcher to dispatch multiple tasks simultaneously across available agents.

3. **Memory Caching**: MCP model list and tool registry can be cached (default 1-hour TTL).

4. **Batch History Queries**: TaskHistory supports efficient range queries on Timestamp.

5. **Cleanup**: Periodic deletion of old completed tasks (configurable retention period).

---

## Extension Points

### Adding a New Agent Type

1. Add to `AgentType` enum
2. Create interface (e.g., `ICustomAgent : IAgent`)
3. Implement the interface with specialized methods
4. Register in dispatcher's `agents` dictionary
5. Add corresponding Semantic Kernel skill
6. Update tests

### Adding Custom Metrics

Extend `GetStatisticsAsync()` to track agent-specific metrics:
```csharp
var codeAgentMetrics = await orchestrator.GetStatisticsAsync(AgentType.Code);
// Returns: TotalTasks, SuccessRate, AverageExecutionTime, etc.
```

### Custom Task Input/Output Types

Skills can return complex JSON structures beyond plain text:
```csharp
var output = new
{
    code = "...",
    metrics = new { lines = 500, complexity = "high" },
    warnings = new[] { "..." }
};

task.Output = JsonSerializer.Serialize(output);
```

---

## Summary

**DevAgent.Orchestrator** provides a complete system for:
- ✅ Decomposing complex tasks into agent-level subtasks
- ✅ Coordinating execution across 7 specialized agents
- ✅ Persisting state in SQL Server with full audit trails
- ✅ Selecting optimal models/tools via MCP
- ✅ Integrating with DevAgent memory (Phase 2)
- ✅ Handling failures, retries, and cancellations
- ✅ Providing observable metrics and statistics

**Next Phase**: Implement concrete agent classes (RequirementAgent, CodeAgent, etc.) that inherit from base agent interfaces and implement specific business logic.
