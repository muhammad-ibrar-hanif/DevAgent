# DevAgent.Orchestrator – How It All Works Together

## System Flow: From User Request to Agent Execution

### Step 1: User Request Enters the System
```
User: "Build a REST API for employee management with full test coverage"
         ↓
VS Extension or CLI calls:
  CreateTaskAsync(AgentType.Requirement, input)
```

### Step 2: OrchestratorService Creates Initial Task
```csharp
var input = new AgentTaskInput 
{ 
    Description = "Build a REST API for employee management with full test coverage"
};

var task = await orchestrator.CreateTaskAsync(
    agentType: AgentType.Requirement,
    input: input,
    deadline: DateTime.UtcNow.AddDays(1)
);

// Result: Task created in SQL Server
// TaskId = "abc-123"
// Status = Pending
// Input = JSON serialized
// TaskHistory: "Created" action recorded
```

### Step 3: TaskPlanner Decomposes the High-Level Task
```csharp
var plan = await planner.PlanTaskAsync(
    "Build a REST API for employee management with full test coverage",
    context: "See requirements in task abc-123"
);

// Internal flow:
// 1. Call kernel.InvokeAsync(DecomposeTask skill)
// 2. Skill queries memory: "Similar API projects"
// 3. Skill returns JSON: [ { seq: 1, agent: "Requirement", ... }, ... ]
// 4. Parse into PlannedTask objects
// 5. Validate plan (no cycles, valid dependencies)

// Result plan:
[
    PlannedTask { 
        Sequence = 1, 
        Agent = AgentType.Requirement, 
        Description = "Analyze API requirements",
        DependsOn = [],
        Complexity = "low"
    },
    PlannedTask { 
        Sequence = 2, 
        Agent = AgentType.Domain, 
        Description = "Model Employee entity and relationships",
        DependsOn = [1],
        Complexity = "medium"
    },
    PlannedTask { 
        Sequence = 3, 
        Agent = AgentType.Code, 
        Description = "Generate REST API with CRUD operations",
        DependsOn = [2],
        Complexity = "high"
    },
    PlannedTask { 
        Sequence = 4, 
        Agent = AgentType.Test, 
        Description = "Create unit and integration tests",
        DependsOn = [3],
        Complexity = "high"
    },
    PlannedTask { 
        Sequence = 5, 
        Agent = AgentType.Review, 
        Description = "Code quality review",
        DependsOn = [4],
        Complexity = "medium"
    }
]
```

### Step 4: Create Tasks from Plan
```csharp
var createdTasks = new List<AgentTask>();

foreach (var plannedTask in plan)
{
    var taskInput = new AgentTaskInput
    {
        Description = plannedTask.Description,
        Parameters = new Dictionary<string, object>
        {
            ["complexity"] = plannedTask.Complexity
        }
    };

    var task = await orchestrator.CreateTaskAsync(
        agentType: plannedTask.Agent,
        input: taskInput,
        parentTaskId: originalTaskId,  // Link to main task
        deadline: DateTime.UtcNow.AddDays(1)
    );

    createdTasks.Add(task);
    
    // Each task recorded in SQL Server:
    // task-001: Requirement (Pending)
    // task-002: Domain (Pending) [ParentTaskId = task-001]
    // task-003: Code (Pending) [ParentTaskId = task-001]
    // task-004: Test (Pending) [ParentTaskId = task-001]
    // task-005: Review (Pending) [ParentTaskId = task-001]
}
```

### Step 5: Dispatch Tasks in Dependency Order

**Task 1 – RequirementAgent Executes**
```csharp
var task1 = createdTasks[0];  // Sequence 1, no dependencies
var agent1 = new RequirementAgent(...);

// Dispatch
var dispatchedTask = await orchestrator.DispatchTaskAsync(task1.TaskId, agent1);
// → Status: Pending → Running
// → StartedAt: now
// → TaskHistory: "Dispatched" action recorded

// Agent executes
var output = await agent1.ExecuteAsync(
    taskId: task1.TaskId,
    input: task1Input  // "Analyze API requirements"
);

// Agent returns:
// Success: true
// Result: "REST API specification JSON with endpoints, data models, error codes"
// Metadata: { "endpointCount": 12, "models": 3 }

// Update task
task1.Status = AgentTaskStatus.Completed;
task1.Output = JsonSerializer.Serialize(output);
task1.CompletedAt = DateTime.UtcNow;

// Record completion
await orchestrator.RecordActionAsync(
    task1.TaskId,
    actionTaken: "Completed",
    status: AgentTaskStatus.Completed,
    reason: "Agent successfully analyzed requirements",
    details: "Generated OpenAPI 3.0 specification"
);

// SQL Server now contains:
// AgentTasks.task1: Status = Completed, Output = JSON specification
// TaskHistory: Multiple records
//   - Created
//   - Dispatched
//   - Completed
```

**Task 2 – DomainAgent Executes** (depends on Task 1)
```csharp
// Wait for task1 completion (in real orchestration)
var task1Results = await orchestrator.GetTaskAsync(task1.TaskId);
var specification = JsonDocument.Parse(task1Results.Output);

// Create input for DomainAgent by combining spec + requirement
var task2Input = new AgentTaskInput
{
    Description = task2.Description,
    Parameters = new Dictionary<string, object>
    {
        ["specification"] = task1Results.Output,
        ["context"] = "Based on requirements from task-001"
    }
};

var agent2 = new DomainAgent(...);

// Dispatch and execute (same pattern)
var dispatchedTask2 = await orchestrator.DispatchTaskAsync(task2.TaskId, agent2);
var output2 = await agent2.ExecuteAsync(task2.TaskId, task2Input);

// Agent returns domain model:
// {
//     "entities": [
//         { "name": "Employee", "properties": { "id": "int", "name": "string", ... } }
//     ],
//     "relationships": [ ... ],
//     "constraints": [ ... ]
// }

task2.Status = AgentTaskStatus.Completed;
task2.Output = JsonSerializer.Serialize(output2);
// ... continue pattern
```

**Task 3 – CodeAgent Executes** (depends on Task 2)
```csharp
// Get domain model from previous task
var task2Results = await orchestrator.GetTaskAsync(task2.TaskId);
var domainModel = task2Results.Output;

var task3Input = new AgentTaskInput
{
    Description = task3.Description,
    Parameters = new Dictionary<string, object>
    {
        ["specification"] = task1Results.Output,
        ["domainModel"] = domainModel,
        ["language"] = "C#",
        ["framework"] = ".NET 8"
    }
};

// MCP selects best model for CodeAgent
var selectedModel = await mcpService.SelectModelAsync(
    agentType: AgentType.Code,
    taskComplexity: "high",  // Code generation is complex
    requiredCapabilities: new List<string> { "code-generation", "long-context" }
);
// → Returns: qwen2.5-coder-14b (32K context, optimized for coding)

var agent3 = new CodeAgent(mcpService, memoryRepo, logger);

// Agent queries memory for similar code patterns
var codePatterns = await ragQueryService.QueryAsync(
    "REST API CRUD operations with Entity Framework",
    topK: 5,
    MemoryType.ApplicationFlow
);

// CodeAgent generates implementation using LM Studio model
var generatedCode = await agent3.GenerateCodeAsync(
    requirements: specification,
    domainModel: domainModel,
    language: "C#"
);

// Returns complete solution:
// EmployeeService.cs (200 lines)
// EmployeeController.cs (150 lines)
// EmployeeRepository.cs (180 lines)
// Program.cs (with dependency injection setup)

task3.Output = generatedCode;
// Continue pattern...
```

**Task 4 – TestAgent Executes** (depends on Task 3)
```csharp
var codeOutput = (await orchestrator.GetTaskAsync(task3.TaskId)).Output;

var task4Input = new AgentTaskInput
{
    Description = task4.Description,
    Parameters = new Dictionary<string, object>
    {
        ["sourceCode"] = codeOutput,
        ["testFramework"] = "xunit",
        ["coverage"] = 0.95  // Target 95% coverage
    }
};

var agent4 = new TestAgent(...);

// TestAgent generates unit and integration tests
var tests = await agent4.GenerateUnitTestsAsync(
    sourceCode: codeOutput,
    testFramework: "xunit"
);

// Returns test files:
// EmployeeServiceTests.cs (300 lines, 20 test methods)
// EmployeeControllerTests.cs (250 lines, 18 test methods)
// EmployeeRepositoryTests.cs (280 lines, 25 test methods)

task4.Output = tests;
```

**Task 5 – ReviewAgent Executes** (depends on Task 4)
```csharp
var codeOutput = (await orchestrator.GetTaskAsync(task3.TaskId)).Output;
var testOutput = (await orchestrator.GetTaskAsync(task4.TaskId)).Output;

var task5Input = new AgentTaskInput
{
    Description = task5.Description,
    Parameters = new Dictionary<string, object>
    {
        ["code"] = codeOutput,
        ["tests"] = testOutput,
        ["standards"] = "C# coding standards, SOLID principles, .NET best practices"
    }
};

var agent5 = new ReviewAgent(...);

var review = await agent5.ReviewCodeAsync(
    sourceCode: codeOutput,
    standards: "C# standards"
);

// Returns review JSON:
// {
//     "summary": "Good structure, some optimization opportunities",
//     "issues": [
//         { "severity": "warning", "issue": "Missing null checks", "line": 42 },
//         { "severity": "info", "issue": "Consider using LINQ", "line": 95 }
//     ],
//     "suggestions": [ "Add XML documentation", "Implement IDisposable pattern" ]
// }

task5.Output = review;
```

### Step 6: Monitor Task Progress

```csharp
// Get task status
var task = await orchestrator.GetTaskAsync(taskId);
Console.WriteLine($"Status: {task.Status}");  // → "Completed"
Console.WriteLine($"Duration: {(task.CompletedAt - task.StartedAt).TotalSeconds}s");

// Get full history
var history = await orchestrator.GetTaskHistoryAsync(taskId);
foreach (var record in history)
{
    Console.WriteLine($"[{record.Timestamp}] {record.ActionTaken}: {record.Reason}");
}
// Output:
// [2024-01-15 10:00:00] Created: Task created and queued
// [2024-01-15 10:00:01] Dispatched: Dispatched to RequirementAgent
// [2024-01-15 10:03:45] Completed: Agent RequirementAgent execution result
```

### Step 7: Aggregate Results

```csharp
// Get parent task status
var mainTask = await orchestrator.GetTaskAsync("abc-123");
Console.WriteLine($"Main Task: {mainTask.Status}");  // → "Completed"

// Get all child tasks (from plan)
var childTasks = await orchestrator.GetTasksByStatusAsync(
    AgentTaskStatus.Completed,
    limit: 10
);

// Compile all outputs
var finalResults = new
{
    specification = JsonDocument.Parse(childTasks[0].Output),  // Task 1
    domainModel = JsonDocument.Parse(childTasks[1].Output),    // Task 2
    sourceCode = childTasks[2].Output,                         // Task 3
    tests = childTasks[3].Output,                              // Task 4
    review = JsonDocument.Parse(childTasks[4].Output),         // Task 5
    totalDuration = childTasks.Sum(t => 
        (t.CompletedAt - t.StartedAt)?.TotalSeconds ?? 0),
    executedAt = DateTime.UtcNow
};

// Return to user or save to artifact repository
```

---

## Error Handling Example

### Scenario: CodeAgent Fails (Timeout)

```csharp
try
{
    var output = await agent3.ExecuteAsync(task3.TaskId, task3Input);
}
catch (OperationCanceledException ex)
{
    // Code generation timed out after 30 seconds
    
    task3.Status = AgentTaskStatus.Failed;
    task3.ErrorMessage = "Code generation timeout";
    task3.ErrorStackTrace = ex.StackTrace;
    task3.CompletedAt = DateTime.UtcNow;
    
    await orchestrator.RecordActionAsync(
        task3.TaskId,
        actionTaken: "Failed",
        status: AgentTaskStatus.Failed,
        reason: "Agent timed out - code generation too complex",
        details: "Timeout after 30 seconds"
    );
    
    // SQL Server records failure
}

// Later: Retry the task
var retriedTask3 = await orchestrator.RetryTaskAsync(
    task3.TaskId,
    reason: "Increasing timeout to 60 seconds for complex code generation"
);

// Task 3 is reset:
// - Status: Pending
// - RetryCount: 1
// - ErrorMessage: null
// - Can be dispatched again to agent
```

---

## Concurrency Example

### Dispatching Multiple Independent Tasks Simultaneously

```csharp
// If we had independent tasks (no dependencies)
var task1 = await orchestrator.CreateTaskAsync(AgentType.Code, input1);
var task2 = await orchestrator.CreateTaskAsync(AgentType.Code, input2);
var task3 = await orchestrator.CreateTaskAsync(AgentType.Test, input3);

// Dispatch all at once
var dispatchTasks = new Task<AgentTask>[]
{
    dispatcher.DispatchAsync(orchestrator, task1, agents),
    dispatcher.DispatchAsync(orchestrator, task2, agents),
    dispatcher.DispatchAsync(orchestrator, task3, agents)
};

var results = await Task.WhenAll(dispatchTasks);

// All three agents execute concurrently
// SQL Server handles concurrent writes safely
// Thread-safe locks prevent race conditions
```

---

## Memory Integration Example

```csharp
// After successful task completion
var task = await orchestrator.GetTaskAsync(taskId);

if (task.Status == AgentTaskStatus.Completed)
{
    // Save decision to memory for future reference
    var decision = new DecisionMemory
    {
        Content = task.Output,  // The generated code or model
        Reason = $"Generated as result of task {taskId}: {task.Input}",
        ReferenceId = taskId    // Link back to orchestrator task
    };

    await memoryRepository.CreateAsync(decision);
    
    // Next time an agent needs similar work:
    var similarDecisions = await ragQueryService.QueryAsync(
        "REST API code generation in C#",
        topK: 3,
        MemoryType.Decision
    );
    
    // Returns previous solutions for inspiration/reuse
}
```

---

## Summary of Component Interactions

```
User Request
    ↓
OrchestratorService.CreateTaskAsync()
    ↓
TaskPlanner.PlanTaskAsync()
    ↓
    Calls → Semantic Kernel DecomposeTask Skill
        ↓
        Queries → DevAgent.Memory (RAG)
        ↓
        Calls → LM Studio via MCP
        ↓
    Returns → PlannedTask[] with dependencies
    ↓
For each PlannedTask:
    ↓
    OrchestratorService.CreateTaskAsync()
        ↓
        Saves → SQL Server (AgentTasks, TaskHistory)
    ↓
    TaskDispatcher.DispatchAsync()
        ↓
        Calls → MCP.SelectModelAsync() for best model
        ↓
        Calls → IAgent.ExecuteAsync()
            ↓
            Agent queries → DevAgent.Memory (RAG)
            ↓
            Calls → LM Studio or external tool via MCP
            ↓
        Returns → AgentTaskOutput
        ↓
    Updates → SQL Server with results
    ↓
    Records → TaskHistory audit trail
    ↓
If failed and retries available:
    ↓
    RetryTaskAsync()
        ↓
        Resets status to Pending
        ↓
        Redispatches to same agent
        ↓
    Continues as above
    ↓
On completion:
    ↓
    Saves → DevAgent.Memory (Decision/FailureMemory)
    ↓
Returns → Results to caller
```

This orchestration enables fully automated, intelligent task execution across 7 specialized agents with complete transparency, auditability, and recovery capabilities.
