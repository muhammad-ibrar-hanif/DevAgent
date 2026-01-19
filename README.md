# DevAgent – Multi-Agent Orchestration System (PHASE 0)

## Overview

**DevAgent** is a local-only, multi-agent orchestration system built in C# / .NET 8. It provides a structured architecture for agent coordination, memory persistence, LLM integration, and Visual Studio extension support.

**Key Principle**: No cloud services, no hosted AI models. All LLM interactions are via **LM Studio** (local, OpenAI-compatible API).

---

## Architecture

### Core Projects (PHASE 0)

The solution follows a strict responsibility model per the Architecture Rules:

#### **1. DevAgent.Orchestrator** (Coordinator)
- **Responsibility**: Coordinates agent workflows and multi-agent interactions
- **Dependencies**: Memory, Mcp, Build, Shared
- **Key Exports**: `IOrchestrator`, `Orchestrator`
- **Phase**: PHASE 3 (Agent Orchestration with Semantic Kernel)

#### **2. DevAgent.Memory** (Sole Persistence Layer)
- **Responsibility**: Persists agent state and maintains append-only memory
- **Dependencies**: Shared only
- **Memory Types**:
  - `BusinessDomainMemory` – Requirements, constraints, API contracts
  - `ApplicationFlowMemory` – Execution paths, state transitions
  - `DecisionMemory` – Design choices and WHY they were made
  - `FailureMemory` – Errors encountered and resolutions
- **Storage**: SQL Server Express (relational) + embedding support for vector retrieval
- **Key Exports**: `IMemoryService`, `MemoryService`, `MemoryDbContext`
- **Phase**: PHASE 2 (Memory System)

#### **3. DevAgent.Mcp** (Model & Tool Control)
- **Responsibility**: Selects LLM models and registers/manages tools (sole model/tool selector)
- **Dependencies**: Shared only
- **Key Exports**: `IMcpService`, `McpService`
- **LM Studio Integration**: OpenAI-compatible API at `http://localhost:1234/v1` (configurable via LlmOptions)
- **Phase**: PHASE 4 (MCP Integration)

#### **4. DevAgent.Build** (Automation)
- **Responsibility**: Test automation and CI/CD pipeline
- **Dependencies**: Shared only
- **Key Exports**: `IBuildService`, `BuildService`
- **Test Framework**: xUnit
- **Phase**: PHASE 5 (Build & Test Automation)

#### **5. DevAgent.VsExtension** (Visual Studio Integration)
- **Responsibility**: VSIX extension for IDE integration
- **Dependencies**: Orchestrator, Shared only
- **Key Exports**: `IVsExtension`, `VsExtension`
- **Phase**: PHASE 6 (Visual Studio Extension)

#### **6. DevAgent.Shared** (Shared Configuration)
- **Responsibility**: Centralized configuration and interfaces (Shared only – no logic)
- **Key Exports**: `LlmOptions`, Shared interfaces
- **Phase**: PHASE 0 (Solution Infrastructure)

#### **7. DevAgent.CLI** (Entry Point)
- **Responsibility**: Console application entry point
- **Dependencies**: Orchestrator, Shared
- **Usage**: Bootstraps DI, initializes services, executes workflows

---

## Tech Stack (Fixed)

| Component | Technology | Notes |
|-----------|-----------|-------|
| Language | C# 12.0 | .NET 8 LTS |
| IDE | Visual Studio | VSIX extension model |
| AI Runtime | LM Studio | Local only, OpenAI-compatible |
| Primary LLM | Qwen2.5-Coder-14B | Via LM Studio |
| Orchestration | Microsoft Semantic Kernel 1.68.0 | Agent framework |
| MCP | ModelContextProtocol.Sdk | Model/tool coordination |
| Relational DB | SQL Server Express | Agent state + memory |
| Vector Store | Build5Nines.SharpVector | Embedding-based retrieval |
| Logging | Microsoft.Extensions.Logging | Structured logging |
| DI | Microsoft.Extensions.DependencyInjection | Service registration |
| Testing | xUnit | Unit test framework |

---

## Project Dependencies (Strict Layering)

```
┌─────────────────────────────────────────┐
│   DevAgent.VsExtension                  │ ← IDE Integration
│   (Orchestrator, Shared)                │
└──────────────┬──────────────────────────┘
               │
┌──────────────┴──────────────────────────┐
│   DevAgent.Orchestrator                 │ ← Coordinator
│   (Memory, Mcp, Build, Shared)          │
└─┬──────────────────────────────────┬────┘
  │                                  │
  ▼                                  ▼
┌───────────────┐        ┌───────────────┐
│   Memory      │        │   Mcp         │ ← Persistence
│   (Shared)    │        │   (Shared)    │   & Model/Tool
└───────────────┘        └───────────────┘

  ▼ (indirect via Orchestrator)
┌───────────────┐
│   Build       │ ← Test Automation
│   (Shared)    │
└───────────────┘

        ▼
┌───────────────┐
│   Shared      │ ← Configuration
└───────────────┘
```

### Architectural Constraints

✓ **Orchestrator** is the only coordinator  
✓ **Memory** is the only persistence layer  
✓ **Mcp** is the only model/tool selector  
✓ Cross-project access via **Shared** interfaces only  
✓ No circular dependencies  
✓ Local-only AI (no cloud services)  

---

## Configuration

### LlmOptions (DevAgent.Shared)

```csharp
public sealed class LlmOptions
{
    public string BaseUrl { get; init; } = "http://localhost:1234/v1";
    public string ChatModel { get; init; } = "qwen2.5-coder-14b";
    public string EmbeddingModel { get; init; } = "text-embedding";
}
```

**LM Studio Setup**:
1. Start LM Studio on `http://localhost:1234/v1`
2. Load model: **Qwen2.5-Coder-14B**
3. DevAgent will automatically connect

### SQL Server Express Connection

Default connection string in `Program.cs`:
```
Server=.\SQLEXPRESS;Database=DevAgentDB;Trusted_Connection=True;
```

Database is created automatically via Entity Framework Core migrations.

---

## Memory System

Memory is **append-only** and queryable via embeddings:

```csharp
// Record a business domain constraint
await memoryService.RecordBusinessDomainMemoryAsync(
    "API /v2/items returns 404 for archived ids",
    "Discovered during PHASE 1 testing; affects fallback logic"
);

// Query memory by semantic similarity
var results = await memoryService.QueryBusinessDomainMemoryAsync(
    "archived item behavior",
    topK: 5
);
```

Memory entries include:
- `Id` – Unique identifier
- `Type` – Memory category
- `Content` – What happened
- `Reason` – WHY it was recorded
- `Embedding` – Vector representation (for similarity search)
- `CreatedAt` – Timestamp

---

## Building & Running

### Prerequisites
- .NET 8 SDK
- Visual Studio 2022+
- SQL Server Express
- LM Studio (running on `http://localhost:1234/v1`)

### Build
```bash
dotnet build
```

### Run CLI
```bash
dotnet run --project DevAgent.CLI/DevAgent.CLI.csproj
```

### Expected Output
```
Initializing DevAgent Orchestrator initialized!
Resuming task: sample-task-id
```

---

## Execution Phases

- **PHASE 0** – Solution Infrastructure ✅ (Complete)
- **PHASE 1** – Local LLM Connectivity (LM Studio)
- **PHASE 2** – Memory System (Domain, Flow, Decision, Failure)
- **PHASE 3** – Agent Orchestration (Semantic Kernel)
- **PHASE 4** – MCP Integration (Model & Tool Control)
- **PHASE 5** – Build & Test Automation
- **PHASE 6** – Visual Studio Extension (VSIX)
- **PHASE 7** – DevOps & Pull Request Automation

---

## Development Rules

1. **One Phase at a Time** – Complete full phase before starting next
2. **Explain Before Coding** – Design intent precedes implementation
3. **Never Skip Phases** – Sequential execution only
4. **Memory is Append-Only** – All changes include WHY reasoning
5. **Memory is Queryable** – Embeddings enable semantic retrieval
6. **No Circular Dependencies** – Strict layering enforced
7. **Local-Only AI** – No cloud services, no hosted models

---

## Project File Manifest

```
DevAgent.sln
├── DevAgent.Orchestrator/
│   ├── DevAgent.Orchestrator.csproj
│   ├── IOrchestrator.cs
│   └── Orchestrator.cs
├── DevAgent.Memory/
│   ├── DevAgent.Memory.csproj
│   ├── Entities/
│   │   ├── MemoryEntry.cs
│   │   └── AgentState.cs
│   ├── MemoryDbContext.cs
│   ├── IMemoryService.cs
│   └── MemoryService.cs
├── DevAgent.Mcp/
│   ├── DevAgent.Mcp.csproj
│   ├── IMcpService.cs
│   └── McpService.cs
├── DevAgent.Build/
│   ├── DevAgent.Build.csproj
│   ├── IBuildService.cs
│   └── BuildService.cs
├── DevAgent.VsExtension/
│   ├── DevAgent.VsExtension.csproj
│   ├── IVsExtension.cs
│   └── VsExtension.cs
├── DevAgent.Shared/
│   ├── DevAgent.Shared.csproj
│   └── Configuration/
│       └── LlmOptions.cs
├── DevAgent.CLI/
│   ├── DevAgent.CLI.csproj
│   └── Program.cs
├── DevAgent.Core/ (Legacy – migrate to Orchestrator)
├── DevAgent.Persistence/ (Legacy – migrate to Memory)
├── DevAgent.Tools/ (Legacy – migrate to Mcp)
├── DevAgent.LLM/ (Legacy – migrate to Memory)
├── DevAgent.Models/ (Legacy – can be deprecated)
└── README.md (this file)
```

---

## Next Steps (PHASE 1)

1. Ensure LM Studio is running on `http://localhost:1234/v1`
2. Implement full LLM connectivity in `DevAgent.Memory` and `DevAgent.Orchestrator`
3. Add embedding generation for memory retrieval
4. Create integration tests
5. Document API contracts in BusinessDomainMemory

---

## Support

For architecture questions, refer to:
- `/docs/02_ARCHITECTURE_RULES.md`
- `/docs/03_EXECUTION_PHASES.md`
- `/docs/05_CODING_RULES.md`

For memory system details:
- `/docs/06_MEMORY_RULES.md`

---

**DevAgent PHASE 0 – Complete** ✅
