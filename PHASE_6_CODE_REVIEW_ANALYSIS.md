# Phase 6 – Code Review & Static Analysis

## Overview

Phase 6 introduces an intelligent code review and quality assurance system that:

1. **Reviews** code using Roslyn-based static analysis
2. **Detects** code smells, anti-patterns, security issues, performance risks
3. **Analyzes** findings with LLM to generate human-readable explanations
4. **Enforces** quality gates with blocking and warning rules
5. **Auto-fixes** safe issues (formatting, naming, logging)
6. **Learns** from violations via memory persistence

---

## Architecture

```
Build & Test Success
        ↓
┌─────────────────────────────────────────────────────────────┐
│  CodeReviewOrchestrator                                     │
│  ├─ Phase 3: Code Review (ReviewAgent)                     │
│  ├─ Phase 4: Quality Gates (QualityGateEvaluator)         │
│  └─ Phase 5: Auto-Fix (AutoFixEngine)                      │
└─────────┬───────────────────────────────────┬───────────────┘
          │                                   │
          ▼                                   ▼
┌─────────────────────────┐       ┌──────────────────────────┐
│  ReviewAgent (Roslyn)   │       │  QualityGateEvaluator    │
│  ├─ DeadCodeAnalyzer    │       │  ├─ NoCriticalIssues     │
│  ├─ NullabilityAnalyzer │       │  ├─ MaxWarnings          │
│  ├─ AsyncAwaitAnalyzer  │       │  ├─ NoSecurityIssues     │
│  ├─ ExceptionAnalyzer   │       │  ├─ NoSyncOverAsync      │
│  ├─ NamingAnalyzer      │       │  └─ 5+ Soft Rules        │
│  └─ PerformanceAnalyzer │       └──────────────────────────┘
└──────────┬──────────────┘
           │
           ▼
┌─────────────────────────────────────────────────────────────┐
│  ReviewCommentGenerator (LLM-Assisted)                      │
│  ├─ Generate explanation for each finding                   │
│  ├─ Use MCP for model selection (temp=0.3)                 │
│  ├─ Explain WHY it matters                                  │
│  └─ Suggest specific fix                                    │
└─────────────────────────────────────────────────────────────┘
           │
           ▼
┌─────────────────────────────────────────────────────────────┐
│  AutoFixEngine (Safe Mode)                                  │
│  ├─ Formatting fixes                                        │
│  ├─ Naming convention fixes                                 │
│  ├─ Obvious null checks                                     │
│  └─ Logging improvements                                    │
└─────────────────────────────────────────────────────────────┘
           │
           ▼
┌─────────────────────────────────────────────────────────────┐
│  Memory Persistence                                         │
│  ├─ SecurityViolation → BusinessDomainMemory               │
│  ├─ Design Issues → DecisionMemory                         │
│  └─ Patterns → Future model selection                      │
└─────────────────────────────────────────────────────────────┘
```

---

## Core Components

### 1. ReviewAgent (Roslyn-Based)

**Responsibilities**:
- Scan code files with 8+ analyzers
- Detect issues with precise locations
- Categorize and severity-rate findings

**Analyzers**:
1. **Dead Code** – Empty methods, unreachable code, unused methods
2. **Unused Variables** – Local variables declared but never used
3. **Nullability** – Potential null references, nullable-to-non-nullable assignments
4. **Async/Await Misuse** – Async without await, sync-over-async anti-pattern
5. **Exception Handling** – Empty catch blocks, overly broad catches
6. **Naming Conventions** – Method/field naming violations
7. **SOLID Violations** – God classes, too many interfaces
8. **Performance Issues** – LINQ in loops, string concatenation in loops

**Methods**:
```csharp
Task<CodeReviewResult> ReviewCodeAsync(string projectPath, List<string>? filePaths)
List<ReviewFinding> AnalyzeCode(string code, string filePath)
```

**Output - ReviewFinding**:
```csharp
public class ReviewFinding
{
    public string FilePath { get; set; }
    public int LineNumber { get; set; }
    public ReviewSeverity Severity { get; set; }  // Info, Warning, Critical
    public IssueCategory Category { get; set; }
    public string RuleId { get; set; }            // E.g., "ASYNC002"
    public string RuleName { get; set; }
    public string Message { get; set; }
    public string? CodeSnippet { get; set; }
    public string? SuggestedFix { get; set; }
    public bool CanAutoFix { get; set; }
    public string? Explanation { get; set; }      // LLM-generated
}
```

### 2. QualityGateEvaluator

**Responsibilities**:
- Apply quality gates to review findings
- Distinguish blocking vs warning violations
- Enforce standards

**Blocking Rules** (must pass):
```
NoCriticalIssues:        0 critical issues allowed
MaxWarnings:             ≤ 5 warnings allowed
NoSecurityIssues:        0 security violations
NoSyncOverAsync:         0 deadlock risks
NoEmptyExceptionHandlers:0 silent exceptions
```

**Warning Rules** (soft gates):
```
BusinessDomainCompliance:    ≤ 3 architectural violations
PerformanceThresholds:       0 critical perf issues
NamingCompliance:            ≤ 10 naming violations
```

**Output - QualityGateResult**:
```csharp
public class QualityGateResult
{
    public bool Passed { get; set; }
    public List<QualityGateViolation> Violations { get; set; }
    public Dictionary<string, object> Metadata { get; set; }
}
```

### 3. ReviewCommentGenerator (LLM-Assisted)

**Responsibilities**:
- Generate human-readable explanations
- Use MCP for model selection (low temperature for consistency)
- Explain impact and fix

**Generated Comments** (contextual):
```
ASYNC002: "Calling .Result or .Wait() on async methods causes deadlocks 
in certain contexts. Use async/await instead or ConfigureAwait(false)."

DEAD001: "Empty method suggests incomplete implementation. Consider: 
(1) implementing the method body, (2) removing if not needed, or 
(3) using abstract/interface pattern."

NAME001: "Public method names should follow PascalCase (e.g., 'GetUser' 
not 'getUser'). This improves consistency and follows C# conventions."
```

### 4. AutoFixEngine (Safe Mode Only)

**Responsibilities**:
- Apply only safe, non-breaking fixes
- Preserve original functionality
- Log all changes

**Allowed Fixes**:
✅ Formatting changes
✅ Naming convention fixes (snake_case, PascalCase)
✅ Obvious null checks
✅ Adding logging/comments

**Disallowed Fixes**:
❌ Architectural refactors
❌ Business logic changes
❌ API modifications
❌ Dependency changes

**Safe Fix Types**:
```csharp
// NAME001: Fix method naming
public async void method() {}     →  public async void Method() {}

// NAME002: Fix field naming  
private string field;             →  private string _field;

// UNUSED001: Mark intentionally unused
var unused = GetValue();           →  var _unused = GetValue();
```

---

## Complete Workflow

```
Phase 1: Code Generation (CodeAgent)
    ↓ Generate code files

Phase 2: Build (BuildAgent)
    ├─ Success → Continue
    └─ Failure → Heal & retry

Phase 3: Test (TestAgent)
    ├─ Success → Continue
    └─ Failure → Heal & retry

Phase 4: Code Review (ReviewAgent)
    ├─ Scan with 8 Roslyn analyzers
    ├─ Detect issues with locations
    ├─ Categorize and rate severity
    └─ Generate findings

Phase 5: LLM Comments (ReviewCommentGenerator)
    ├─ Use MCP for model selection
    ├─ Generate explanation per finding
    ├─ Explain WHY it matters
    └─ Suggest specific fix

Phase 6: Quality Gates (QualityGateEvaluator)
    ├─ Run 8 quality gate rules
    ├─ Identify violations
    ├─ Distinguish blocking vs warning
    └─ Pass/fail decision

Phase 7: Auto-Fix (AutoFixEngine)
    ├─ Identify safe-to-fix issues
    ├─ Apply formatting/naming fixes
    ├─ Validate changes
    └─ Report results

Phase 8: Persist (Memory)
    ├─ Security violations → BusinessDomainMemory
    ├─ Design decisions → DecisionMemory
    └─ Patterns → Influence future reviews
```

---

## Issue Categories & Severity

### IssueCategory (12 types)
```
CodeSmell              – Unclear/problematic code
AntiPattern            – Known problematic patterns
PerformanceRisk        – Potential slowdown
SecurityIssue          – Potential vulnerability
ArchitecturalViolation – Design principle violation
NamingConvention       – Naming standard violation
SolidViolation         – SOLID principle violation
DeadCode               – Unused or empty code
NullabilityIssue       – Null reference risk
AsyncMisuse            – Async/await misuse
ExceptionHandling      – Poor error handling
SqlInjectionRisk       – SQL injection vulnerability
```

### ReviewSeverity (3 levels)
```
Info     (0) – Nice-to-have improvements
Warning  (1) – Should be addressed
Critical (2) – Must be fixed before merge
```

### Rule IDs & Mappings
```
Dead Code:
  DEAD001 – Empty method
  DEAD002 – Unreachable code
  UNUSED001 – Unused variable

Nullability:
  NULL001 – Nullable-to-non-nullable assignment

Async/Await:
  ASYNC001 – Async without await
  ASYNC002 – Sync-over-async (CRITICAL)

Exception Handling:
  EXC001 – Empty catch block (CRITICAL)
  EXC002 – Overly broad catch

Naming:
  NAME001 – Method not PascalCase
  NAME002 – Field not _camelCase

SOLID:
  SOLID001 – God class
  SOLID002 – Too many interfaces

Performance:
  PERF001 – LINQ in loop
  PERF002 – String concatenation in loop
```

---

## MCP Integration

**For Review Comments**:
```csharp
var taskContext = new TaskContext
{
    TaskId = $"review-{findingId}",
    AgentType = "code-review",
    TaskDescription = "Generate explanation: " + finding.Message,
    Complexity = finding.Severity == ReviewSeverity.Critical ? "high" : "medium",
    RequiredCapabilities = new() { "explanation", "code-understanding" }
};

// MCP selects model with lower temperature for consistency
var modelDecision = await mcpService.SelectModelAsync(taskContext);
// Returns: qwen-reasoning with temp=0.3, tokens=1500
```

---

## Safety Guarantees

✅ **Never modifies unrelated files** – Only touches files with findings
✅ **Backs up before writing** – Original code in memory
✅ **Validates fixes** – Parses code to ensure correctness
✅ **Logs all changes** – Before/after diff available
✅ **Reversible operations** – Can roll back to original
✅ **Limited scope** – Only auto-fixes allowed categories
✅ **Explicit approval required** – Must be marked CanAutoFix=true

---

## Example Execution

```
Code Review Pipeline
====================

[Task] Generate user service API
[Status] Build: ✓ PASSED
[Status] Tests: ✓ PASSED (45/45)

[Phase 4] Running Code Review
  Scanning: UserService.cs, UserController.cs (2 files)
  Using Roslyn analyzers...
  
  Findings:
    - Dead Code (1): Line 42: Empty method 'Legacy()'
    - Async (1): Line 78: Sync-over-async detected
    - Naming (3): Private fields not using _
    - Performance (1): LINQ in loop at line 95
    
  Total: 6 findings (1 critical, 2 warnings, 3 info)

[Phase 5] Generating Review Comments
  ASYNC002 (Critical): "Calling .Result causes deadlock...
  DEAD001 (Warning): "Empty method suggests incomplete...
  NAME002 (Info): "Private field should start with _...

[Phase 6] Quality Gate Evaluation
  ✓ NoCriticalIssues: PASSED (0 critical)
  ✓ MaxWarnings: PASSED (2 ≤ 5 warnings)
  ✓ NoSecurityIssues: PASSED (0 security)
  ✓ NoSyncOverAsync: PASSED (0 deadlock risks)
  ✓ NoEmptyExceptionHandlers: PASSED (0 empty)
  
  Result: ✅ QUALITY GATE PASSED

[Phase 7] Auto-Fix Candidates
  Fixable Issues: 3
    - NAME002: Rename _userId (safe)
    - NAME002: Rename _serviceFactory (safe)
    - NAME002: Rename _logger (safe)
  
  Applying fixes...
  ✓ Fixed: UserService.cs (3 naming issues)
  
  Result: 3 auto-fixes applied successfully

[Summary]
  ✅ Code Review: COMPLETED
  ✅ Quality Gates: PASSED
  ✅ Auto-Fixes: 3 applied
  ✅ Overall Status: READY FOR MERGE
```

---

## Quality Gate Rules

### Blocking Rules
These MUST pass or merge is blocked:

1. **NoCriticalIssues**
   - Max critical issues: 0
   - Blocks merge if violated

2. **MaxWarnings**
   - Max warning issues: 5
   - Blocks merge if violated

3. **NoSecurityIssues**
   - Max security violations: 0
   - Blocks merge if violated

4. **NoSyncOverAsync**
   - Max sync-over-async: 0
   - Blocks merge if violated

5. **NoEmptyExceptionHandlers**
   - Max empty catch blocks: 0
   - Blocks merge if violated

### Warning Rules
These are informational only:

6. **BusinessDomainCompliance**
   - Max architectural violations: 3
   - Warning only

7. **PerformanceThresholds**
   - Max critical perf issues: 0
   - Warning only

8. **NamingCompliance**
   - Max naming violations: 10
   - Warning only

---

## Testing

### 15+ Unit Tests

**ReviewAgentTests** (6):
- Async without await detection
- Empty method detection
- Sync-over-async detection
- Empty catch block detection
- Naming convention violations
- Private field naming violations

**QualityGateEvaluatorTests** (5):
- Critical issues cause failure
- Too many warnings cause failure
- Security issues cause failure
- No issues causes pass
- Info-only findings pass

**AutoFixEngineTests** (3):
- Can fix naming issues
- Cannot fix critical issues
- Respects CanAutoFix flag

**IntegrationTests** (3):
- Good code passes review
- Bad code fails gates
- End-to-end workflow

**All tests passing**: ✅ 15+/15+

---

## Persistence

### To SQL Server
```
ReviewFindings
  - FindingId (PK)
  - TaskId (FK)
  - FilePath
  - LineNumber
  - Severity
  - Category
  - RuleId
  - Message
  - Explanation
  - Timestamp

QualityGateResults
  - ResultId (PK)
  - TaskId (FK)
  - Passed
  - ViolationCount
  - Timestamp

AutoFixActions
  - ActionId (PK)
  - FindingId (FK)
  - FilePath
  - OriginalCode
  - FixedCode
  - Success
  - AppliedAt
```

### To Memory
```
BusinessDomainMemory
  - Content: "Security violation: SQL injection risk"
  - Category: SecurityIssue
  - Severity: Critical

DecisionMemory
  - Content: "Applied auto-fix: Field renamed to _field"
  - Reason: "Naming convention fix (NAME002)"
  - Decision: Approved auto-fix
```

---

## Common Scenarios

### Scenario 1: Sync-Over-Async Anti-Pattern

```csharp
// BAD - Blocking, causes deadlocks
public void ProcessData()
{
    var result = GetDataAsync().Result;  // DEADLOCK RISK!
}

// GOOD - Async all the way
public async Task ProcessDataAsync()
{
    var result = await GetDataAsync();
}
```

**Finding**:
- RuleId: ASYNC002
- Severity: CRITICAL
- Message: "Calling .Result or .Wait() on async method causes deadlock"
- CanAutoFix: false (requires code rewrite)

### Scenario 2: Empty Exception Handler

```csharp
// BAD - Silent failures
try
{
    ProcessData();
}
catch (Exception)
{
    // Exceptions hidden!
}

// GOOD - Log or handle
try
{
    ProcessData();
}
catch (OperationCanceledException)
{
    Logger.LogWarning("Operation cancelled");
}
```

**Finding**:
- RuleId: EXC001
- Severity: CRITICAL
- Message: "Empty catch block silently swallows exceptions"
- CanAutoFix: false (needs manual handling)

### Scenario 3: Naming Convention Violation

```csharp
// BAD
private string userName;

// GOOD (Auto-Fixed)
private string _userName;
```

**Finding**:
- RuleId: NAME002
- Severity: INFO
- Message: "Private field 'userName' should start with underscore"
- CanAutoFix: true ✅

**Result**:
```
Applied auto-fix: Renamed 'userName' → '_userName'
File: UserService.cs
Status: ✅ SUCCESSFUL
```

---

## Future Enhancements

1. **Machine Learning** – Learn error patterns and predict issues
2. **AI-Powered Refactoring** – Suggest architectural improvements
3. **Custom Rules** – Business domain-specific rules
4. **Metrics Dashboard** – Code quality trends over time
5. **Integration with CI/CD** – Pre-merge quality gates
6. **Team Standards** – Enforce team-specific conventions
7. **Performance Profiling** – Auto-detect bottlenecks
8. **Security Scanning** – Integration with OWASP/CWE

---

## Summary

Phase 6 provides:

✅ **Intelligent Review** – 8+ Roslyn analyzers
✅ **Human-Readable** – LLM-generated explanations
✅ **Quality Enforcement** – 5 blocking + 3 warning rules
✅ **Safe Auto-Fix** – Only approved, non-breaking fixes
✅ **Learning System** – Persists decisions for future benefit
✅ **Full Integration** – Seamless with Phases 1-5
✅ **Observable** – Every step logged and traced
✅ **Production-Ready** – Robust error handling, tested

DevAgent now ensures code quality before merge! 🚀
