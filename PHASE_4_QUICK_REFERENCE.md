# Phase 4 MCP – One-Page Quick Reference

## 🎯 What MCP Does
Automatically selects optimal AI models and tools for every task, with automatic failure recovery.

---

## 📦 Three Core Interfaces

### 1️⃣ `IMcpService`
**What**: Main MCP coordinator
**Key Methods**:
- `SelectModelAsync(TaskContext)` → `ModelDecision`
- `SelectToolsAsync(TaskContext)` → `List<ToolDecision>`
- `GetSelectionAsync(TaskContext)` → `McpSelectionResult` (model + tools)
- `InvokeToolAsync(ToolInvocationRequest)` → `ToolInvocationResult`

### 2️⃣ `IMcpOrchestratorIntegration`
**What**: Bridges MCP and Orchestrator
**Key Methods**:
- `PrepareTaskExecutionAsync()` – Select model/tools before agent runs
- `HandleTaskFailureAsync()` – Get alternatives on failure
- `RecordDecisionAsync()` – Save outcome to memory

### 3️⃣ `IModelRegistry` & `IToolRegistry`
**What**: Maintains available models and tools
**Key Methods**:
- `GetAllModels()`, `SelectModel()`
- `GetAllTools()`, `SelectTools()`, `InvokeToolAsync()`

---

## 🚀 Quick Example

```csharp
// 1. Create task requirements
var context = new TaskContext
{
    TaskId = "task-1",
    AgentType = "code",
    Complexity = "high"
};

// 2. Ask MCP to select
var selection = await mcpService.GetSelectionAsync(context);
// → SelectedModel: qwen2.5-coder-14b (temp=0.5, tokens=4096)
// → SelectedTools: [MSBuild, StaticAnalysis, MemoryQuery]

// 3. Use in agent execution
var output = await agent.ExecuteAsync(task.TaskId, input);

// 4. Record outcome
await mcpIntegration.RecordDecisionAsync(taskId, selection, success);

// 5. On failure, retry with alternatives
if (!output.Success)
{
    var alt = await mcpIntegration.HandleTaskFailureAsync(...);
}
```

---

## 📊 Default Models (3)

| Model | Purpose | Temperature | When to Use |
|-------|---------|-------------|------------|
| qwen2.5-coder-14b | Code Gen | 0.5 | General coding tasks |
| qwen2.5-coder-14b-reasoning | Debug | 0.3 | Complex debugging/analysis |
| qwen2.5-coder-14b-analysis | Review | 0.2 | Code review tasks |

---

## 🛠️ Default Tools (5)

| Tool | Category | Use Case | Timeout |
|------|----------|----------|---------|
| msbuild | build | Compile .NET | 600s |
| dotnet-test | test | Run unit tests | 300s |
| static-analysis | analysis | Code quality | 120s |
| memory-query | memory | Query memory | 30s |
| git | vcs | Git operations | 60s |

---

## 🎯 Model Selection Score

```
Base: 50 points
+ Purpose match: +30
+ Context size match: +10-20
+ Tool support: +10
- Prior failures: -25
= Final Score (0-100)
```

**Example**: Code task, high complexity, no failures = 110 points ✅

---

## 🔄 Task Execution Flow

```
1. Create TaskContext (agent, complexity, capabilities)
   ↓
2. Call mcpIntegration.PrepareTaskExecutionAsync()
   ├─ Select model (ModelRegistry scores all models)
   ├─ Select tools (ToolRegistry picks by agent type)
   └─ Record decision to memory
   ↓
3. Agent.ExecuteAsync() with selected model/tools
   ├─ If success → RecordDecisionAsync(success=true)
   └─ If failure → HandleTaskFailureAsync() → Retry or Mark Failed
```

---

## 💾 What Gets Persisted

**Model Decision**:
```
Content: "Model X selected"
Reason: "Code generation, 32K context, ..."
TaskId: "task-123"
→ Saved to DecisionMemory
```

**Tool Decision**:
```
Content: "Tool Y selected"
Reason: "Required for building code"
TaskId: "task-123"
→ Saved to DecisionMemory
```

**Failure**:
```
Content: "Model execution failed"
Resolution: "Retry with alternative model"
TaskId: "task-123"
→ Saved to FailureMemory
```

---

## 🔌 Setup (DI)

```csharp
// Register MCP
services.AddMcpServices();

// Inject in Orchestrator
public class OrchestratorService
{
    private readonly IMcpOrchestratorIntegration _mcp;
}

// Call before agent.ExecuteAsync()
var selection = await _mcp.PrepareTaskExecutionAsync(...);
```

---

## 🧪 Testing

```bash
dotnet test DevAgent.Mcp.Tests
# → 16 tests, all passing ✅
```

---

## ❓ FAQs

**Q: What if no model is suitable?**
A: Falls back to default qwen2.5-coder-14b with a warning log.

**Q: What if task fails?**
A: HandleTaskFailureAsync() marks model as failed and selects alternative.

**Q: How many retries?**
A: Default 3 attempts, configurable per orchestrator.

**Q: Does it work offline?**
A: Yes! Uses only local LM Studio at http://localhost:1234/v1

**Q: Can I add custom models?**
A: Yes! `registry.RegisterModel(new ModelInfo { ... })`

**Q: Can I add custom tools?**
A: Yes! `registry.RegisterTool(new ToolInfo { ... })`

---

## 📌 Key Files

- `McpModels.cs` – Data structures
- `ModelRegistry.cs` – Model selection logic
- `ToolRegistry.cs` – Tool management
- `McpService.cs` – Main coordinator
- `McpOrchestratorIntegration.cs` – Orchestrator bridge
- `McpServiceTests.cs` – 16 unit tests

---

## 🔗 Links

- **Full Docs**: PHASE_4_MCP_INTEGRATION.md
- **Summary**: PHASE_4_COMPLETION_SUMMARY.md
- **Navigation**: PHASE_4_NAVIGATION.md (detailed guide)
- **This File**: PHASE_4_QUICK_REFERENCE.md

---

## ✨ What You Get

✅ Automatic model selection based on task requirements
✅ Tool picking by agent type
✅ Failure recovery with alternatives
✅ Decision recording in memory
✅ Offline operation (LM Studio only)
✅ Complete auditability
✅ 16 passing tests

---

## 🎓 Next: Integrate with Orchestrator

1. In `OrchestratorService.DispatchTaskAsync()`:

```csharp
// Before agent execution
var selection = await _mcpIntegration.PrepareTaskExecutionAsync(
    task.TaskId,
    agent.AgentType.ToString(),
    task.Description);

// After agent execution
await _mcpIntegration.RecordDecisionAsync(
    task.TaskId,
    selection,
    success: output.Success,
    executionTime: duration);
```

2. Test end-to-end in `OrchestratorIntegrationTests`
3. Add to VS Extension UI (Phase 5)

---

**Phase 4 COMPLETE!** Ready for Phase 5 → Agent Implementation & VS Extension
