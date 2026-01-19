# Phase 5 – Build, Test, and Self-Healing Execution

## Overview

Phase 5 introduces an intelligent, self-healing execution system that:
1. **Builds** .NET projects and captures compiler errors
2. **Tests** projects and captures test failures
3. **Analyzes** failures to determine root causes
4. **Generates fixes** using MCP-selected models and temperature settings
5. **Retries** with automatic fixes up to configurable limits
6. **Learns** from failures via memory persistence

---

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│  Application Code (CodeAgent generates code)                │
└───────────────────────┬─────────────────────────────────────┘
                        │
                        ▼
┌─────────────────────────────────────────────────────────────┐
│  SelfHealingOrchestrator                                    │
│  ├─ Phase 1: Generate Code (CodeAgent)                     │
│  ├─ Phase 2: Build (BuildAgent)                            │
│  ├─ Phase 3: Heal Build Failures (DebugAgent + MCP)       │
│  ├─ Phase 4: Test (TestAgent)                              │
│  └─ Phase 5: Heal Test Failures (DebugAgent + MCP)         │
└─────────┬───────────────────────────────────┬───────────────┘
          │                                   │
          ▼                                   ▼
┌─────────────────────────┐       ┌──────────────────────────┐
│  BuildAgent             │       │  TestAgent               │
│  ├─ Build()             │       │  ├─ RunTestsAsync()     │
│  ├─ Restore()           │       │  └─ Parse test output   │
│  └─ Clean()             │       └──────────────────────────┘
│  Captures:              │
│  • Compiler errors      │
│  • Warnings             │
│  • Build logs           │
└─────────────────────────┘
          │
          ▼
┌─────────────────────────────────────────────────────────────┐
│  FailureAnalyzer                                            │
│  ├─ AnalyzeBuildFailure()                                   │
│  ├─ AnalyzeTestFailure()                                    │
│  ├─ CategorizeError()                                       │
│  └─ Determine fix difficulty & approach                     │
└──────┬──────────────────────────────────────────────────────┘
       │
       ▼
┌─────────────────────────────────────────────────────────────┐
│  DebugAgent (MCP Integration)                               │
│  ├─ Select debugging model (reasoning variant)              │
│  ├─ Adjust temperature (lower for focus)                    │
│  ├─ Generate code fixes                                     │
│  └─ Apply fixes safely                                      │
└──────┬──────────────────────────────────────────────────────┘
       │
       ▼
┌─────────────────────────────────────────────────────────────┐
│  Memory Persistence                                         │
│  ├─ Failures → FailureMemory                                │
│  ├─ Decisions → DecisionMemory                              │
│  └─ Influence future MCP selections                         │
└─────────────────────────────────────────────────────────────┘
```

---

## Core Components

### 1. BuildAgent

**Responsibilities**:
- Compile .NET projects using MSBuild or dotnet CLI
- Capture compiler errors and warnings with precise locations
- Extract error codes (CS####) and messages

**Methods**:
```csharp
Task<BuildResult> BuildAsync(string projectPath, string config)
Task<BuildResult> RestoreAsync(string projectPath)
Task<BuildResult> CleanAsync(string projectPath, string config)
```

**BuildResult**:
```csharp
public class BuildResult
{
    public bool Success { get; set; }
    public List<CompilationIssue> Errors { get; set; }
    public List<CompilationIssue> Warnings { get; set; }
    public string LogOutput { get; set; }
    public long DurationMs { get; set; }
}
```

**CompilationIssue**:
```csharp
public class CompilationIssue
{
    public string FilePath { get; set; }
    public int LineNumber { get; set; }
    public int ColumnNumber { get; set; }
    public string Code { get; set; }     // CS0246, CS0103, etc.
    public string Message { get; set; }
    public bool IsError { get; set; }
}
```

### 2. TestAgent

**Responsibilities**:
- Execute `dotnet test` on test projects
- Parse test output to extract pass/fail counts
- Capture detailed failure information (stack traces, messages)

**Methods**:
```csharp
Task<TestResult> RunTestsAsync(string testProjectPath, string? filter)
Task<TestResult> RunSpecificTestsAsync(string testProjectPath, List<string> testNames)
```

**TestResult**:
```csharp
public class TestResult
{
    public bool Success { get; set; }
    public int PassedCount { get; set; }
    public int FailedCount { get; set; }
    public int SkippedCount { get; set; }
    public List<FailedTest> FailedTests { get; set; }
    public long DurationMs { get; set; }
}
```

**FailedTest**:
```csharp
public class FailedTest
{
    public string TestName { get; set; }
    public string FailureMessage { get; set; }
    public string StackTrace { get; set; }
    public string FailureType { get; set; }  // AssertionFailure, Exception, Timeout
}
```

### 3. FailureAnalyzer

**Responsibilities**:
- Categorize errors and determine root causes
- Identify common patterns (MissingUsing, TypeMismatch, NullReference, etc.)
- Recommend fix approaches and difficulty levels

**Methods**:
```csharp
FailureAnalysis AnalyzeBuildFailure(BuildResult result)
FailureAnalysis AnalyzeTestFailure(TestResult result)
ErrorCategory CategorizeError(string errorCode)
```

**FailureAnalysis**:
```csharp
public class FailureAnalysis
{
    public string RootCause { get; set; }
    public string Severity { get; set; }           // low, medium, high, critical
    public List<string> AffectedFiles { get; set; }
    public List<ErrorPattern> ErrorPatterns { get; set; }
    public List<string> SuggestedApproaches { get; set; }
    public bool IsQuickFix { get; set; }
    public float RecommendedTemperature { get; set; }  // 0.3 for debugging
    public int RecommendedMaxTokens { get; set; }
}
```

### 4. CodeFix

**Represents a proposed code fix**:
```csharp
public class CodeFix
{
    public string FixId { get; set; }
    public string FilePath { get; set; }
    public string OriginalCode { get; set; }
    public string FixedCode { get; set; }
    public int LineNumber { get; set; }
    public string Reasoning { get; set; }
    public float Confidence { get; set; }           // 0-1
    public string AddressedIssue { get; set; }
    public string? ModelUsed { get; set; }
}
```

### 5. SelfHealingAttempt

**Tracks each healing attempt**:
```csharp
public class SelfHealingAttempt
{
    public string AttemptId { get; set; }
    public string TaskId { get; set; }
    public int AttemptNumber { get; set; }
    public string FailureDescription { get; set; }
    public string FailureType { get; set; }         // "build" or "test"
    public List<CodeFix> ProposedFixes { get; set; }
    public List<string> AppliedFixIds { get; set; }
    public BuildResult? BuildResultAfterFix { get; set; }
    public TestResult? TestResultAfterFix { get; set; }
    public bool Succeeded { get; set; }
}
```

### 6. SelfHealingOrchestrator

**Main orchestrator**:
```csharp
Task<TaskExecutionResult> ExecuteWithSelfHealingAsync(
    string taskId,
    IAgent agent,                    // CodeAgent
    IBuildAgent buildAgent,
    ITestAgent testAgent,
    AgentTaskInput input);
```

**TaskExecutionResult**:
```csharp
public class TaskExecutionResult
{
    public string TaskId { get; set; }
    public string Status { get; set; }                    // "success", "failed", "max_retries"
    public string? CodeOutput { get; set; }
    public BuildResult? FinalBuildResult { get; set; }
    public TestResult? FinalTestResult { get; set; }
    public List<SelfHealingAttempt> HealingAttempts { get; set; }
    public long TotalDurationMs { get; set; }
    public bool Succeeded { get; set; }
}
```

---

## Self-Healing Workflow

### Phase 1: Code Generation
```
CodeAgent generates initial code
    ↓
Save to disk
```

### Phase 2: Build
```
BuildAgent.BuildAsync()
    ├─ Success → Go to Phase 4 (Tests)
    └─ Failure → Go to Phase 3 (Heal)
```

### Phase 3: Heal Build Failures
```
For (attempt = 1; attempt <= 3; attempt++)
    ├─ Analyze failure (FailureAnalyzer)
    ├─ Select debugging model (MCP: qwen-reasoning, temp=0.3)
    ├─ Generate fix prompt with error details
    ├─ Apply fixes (safely, single file at a time)
    ├─ Rebuild
    ├─ If success → break
    ├─ Record attempt to DecisionMemory
    └─ Record failure to FailureMemory
```

### Phase 4: Test
```
TestAgent.RunTestsAsync()
    ├─ Success → Phase Complete (status=success)
    └─ Failure → Go to Phase 5 (Heal)
```

### Phase 5: Heal Test Failures
```
For (attempt = 1; attempt <= 2; attempt++)
    ├─ Analyze failure (FailureAnalyzer)
    ├─ Select debugging model (MCP: qwen-reasoning, temp=0.4)
    ├─ Generate fix targeting test failures
    ├─ Apply fixes
    ├─ Rebuild and retest
    ├─ If success → break
    ├─ Record attempt to DecisionMemory
    └─ Record failure to FailureMemory
```

### Exit Conditions
```
✓ All builds succeed AND all tests pass
    → Status: "success"

✗ Build healing attempts exhausted (3 attempts)
    → Status: "failed"

✗ Test healing attempts exhausted (2 attempts)
    → Status: "failed"

✗ Unhandled exception
    → Status: "error"
```

---

## Error Categories & Fix Difficulty

### Easy Fixes
- **CS0246** (MissingUsing) → Add `using` statement
- **CS1002** (MissingSemicolon) → Add `;`
- **CS0103** (UndefinedName) → Check spelling or add reference

### Medium Fixes
- **CS0029** (TypeMismatch) → Cast or conversion
- **CS0117** (NoMember) → Check member name or type
- **CS8600** (PotentialNull) → Add null checks

### Hard Fixes
- Architectural issues
- Algorithm problems
- Design pattern violations

---

## MCP Integration

When DebugAgent needs to generate fixes:

1. **Create TaskContext**:
```csharp
var context = new TaskContext
{
    TaskId = taskId,
    AgentType = "debug",
    TaskDescription = "Fix build errors: " + analysis.RootCause,
    Complexity = analysis.Severity == "critical" ? "high" : "medium",
    RequiredCapabilities = new() { "reasoning", "code-generation" }
};
```

2. **Select Model**:
```csharp
var modelDecision = await mcpService.SelectModelAsync(context);
// Returns: qwen2.5-coder-14b-reasoning with:
// Temperature: 0.3 (focused)
// MaxTokens: 3000 (detailed fixes)
```

3. **Use in Fix Generation**:
```csharp
var llmPrompt = GenerateFixPrompt(analysis, buildResult);
var fixCode = await llm.GenerateAsync(llmPrompt, 
    temperature: modelDecision.RecommendedTemperature,
    maxTokens: modelDecision.RecommendedMaxTokens);
```

---

## Memory Persistence

### Failures → FailureMemory
```csharp
var failure = new FailureMemory
{
    Content = "Build failed: CS0246 in Program.cs:10",
    Reason = "Missing 'using System.Linq' statement",
    ReferenceId = taskId,
    Resolution = "Add using statement, rebuild"
};
await memoryRepository.CreateAsync(failure);
```

### Decisions → DecisionMemory
```csharp
var decision = new DecisionMemory
{
    Content = "Selected qwen-reasoning model for debugging",
    Reason = "Fix difficulty: medium, requires reasoning",
    ReferenceId = taskId
};
await memoryRepository.CreateAsync(decision);
```

### Learning Influence
```
Future similar tasks:
  • MCP remembers model was successful for this error type
  • Temperature/token adjustment preferences saved
  • Error patterns cached for quick matching
```

---

## Safety Rules

### File Modifications
✓ Modify only necessary files
✓ Keep original backup (in memory/logs)
✓ Log every change with before/after
✓ Atomic operations (all or nothing)

✗ Never delete source files
✗ Never refactor unrelated code
✗ Never change project structure
✗ Never modify config/project files

### Fix Application
```csharp
// Example: Safe file modification
var fileContent = File.ReadAllText(filePath);
var originalContent = fileContent;  // Backup

// Apply fix
var fixedContent = ApplyFix(fileContent, codeFix);

// Validate (parse check, basic syntax)
if (!ValidateCode(fixedContent))
{
    // Rollback
    File.WriteAllText(filePath, originalContent);
    LogError("Fix validation failed, rolled back");
    return false;
}

// Apply and log
File.WriteAllText(filePath, fixedContent);
LogDiff(originalContent, fixedContent);
```

---

## Configuration

### Max Retries
```csharp
private const int MaxRetries = 3;        // Build fixes
private const int MaxTestRetries = 2;    // Test fixes
```

### Temperature Settings
```
Code Generation:     0.5  (creative, but focused)
Debugging:           0.3  (analytical, deterministic)
Test Fixing:         0.4  (balanced approach)
Code Review:         0.2  (precise, conservative)
```

### Token Limits
```
Code Generation:     4096 tokens (full featured)
Debugging:           3000 tokens (focused)
Test Fixing:         2500 tokens (specific)
```

---

## Testing

### Unit Tests
- BuildAgent can parse compiler output
- TestAgent can parse test results
- FailureAnalyzer categorizes errors correctly
- CodeFix models serialize/deserialize

### Integration Tests
- Build → failure → heal → success
- Test → failure → heal → success
- Max retries exhausted → gives up
- Memory persistence working

### Example Test
```csharp
[Fact]
public async Task BuildFailure_AutoHealed_WithinMaxRetries()
{
    // Arrange: Simulate broken code
    WriteBreakingCode("missing-using.cs");
    
    // Act: Run self-healing
    var result = await orchestrator.ExecuteWithSelfHealingAsync(
        "task-1", codeAgent, buildAgent, testAgent, input);
    
    // Assert: Should eventually succeed
    Assert.True(result.Succeeded);
    Assert.InRange(result.HealingAttempts.Count, 1, 3);
}
```

---

## Logging & Observability

Every step is logged:
```
[INFO] Starting self-healing execution for task task-123
[INFO] Phase 1: Generating code with CodeAgent
[INFO] Phase 2: Building project
[WARN] Initial build failed with 5 errors
[INFO] Phase 3: Attempting to heal build failures
[INFO] Build healing attempt 1/3
[INFO] Analyzed: Root cause = "Missing using System.Linq"
[INFO] Selected model: qwen-reasoning (temp=0.3)
[INFO] Generated fix for error CS0246
[INFO] Applied fix to Program.cs:10
[INFO] Rebuilding...
[INFO] Build succeeded after healing attempt 1
[INFO] Phase 4: Running tests
[INFO] Tests passed: 45, failed: 0, skipped: 2
[INFO] Task task-123 completed successfully
[INFO] Total duration: 12500ms
```

---

## Common Scenarios

### Scenario 1: Missing Using Statement
```
Build Error: CS0246 in Program.cs:10
Error: The type or namespace name 'X' could not be found

Analysis:
  Root Cause: Missing namespace
  Severity: low
  Suggested Approaches: [Add using statement]
  IsQuickFix: true

Fix:
  Add: using System.Linq;
  Result: Build succeeds (attempt 1/3)
```

### Scenario 2: Type Mismatch
```
Build Error: CS0029 in Service.cs:25
Error: Cannot implicitly convert type 'string' to 'int'

Analysis:
  Root Cause: Type mismatch
  Severity: medium
  Suggested Approaches: [Cast, Use conversion method]
  IsQuickFix: false

Fix:
  Original: int count = GetCountAsString();
  Fixed:    int count = int.Parse(GetCountAsString());
  Result: Build succeeds (attempt 2/3)
```

### Scenario 3: Test Failure - NullReferenceException
```
Test Failed: MyTests.ShouldParseJson
Error: Object reference not set to an instance of an object
Stack: at JsonParser.Parse() line 42

Analysis:
  Root Cause: Null reference exception
  Severity: high
  Suggested Approaches: [Add null checks, Use defensive programming]
  IsQuickFix: false

Fix:
  Original: var result = parser.Parse(input);
  Fixed:    var result = parser?.Parse(input) ?? JsonValue.Empty;
  Result: Tests pass (attempt 1/2)
```

---

## Future Enhancements

1. **ML-Powered Error Prediction** - Predict which errors are likely before building
2. **Parallel Repair** - Fix multiple independent errors simultaneously
3. **Semantic Analysis** - Understand code intent for smarter fixes
4. **Performance Optimization** - Auto-optimize slow code based on profiling
5. **Refactoring Suggestions** - Suggest architectural improvements
6. **Multi-Model Ensemble** - Use multiple models and vote on best fix
7. **Fix Confidence Scoring** - Estimate success probability before applying
8. **Root Cause Learning** - Build knowledge base of error patterns

---

## Summary

Phase 5 provides a complete self-healing execution system that:

✅ **Automates** build and test cycles
✅ **Analyzes** failures intelligently
✅ **Generates** fixes using MCP-optimized models
✅ **Recovers** from errors with retries
✅ **Learns** from failures via memory
✅ **Operates** safely with proper validation
✅ **Logs** every step for observability
✅ **Integrates** seamlessly with Phases 1-4

The system enables DevAgent to go from code generation → build → test → automatic fixes → success in a single orchestrated workflow.
