namespace DevAgent.Build;

/// <summary>
/// Represents a compilation error or warning.
/// </summary>
public class CompilationIssue
{
    /// <summary>Gets or sets the file path where the issue occurred.</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the line number.</summary>
    public int LineNumber { get; set; }

    /// <summary>Gets or sets the column number.</summary>
    public int ColumnNumber { get; set; }

    /// <summary>Gets or sets the error/warning code (e.g., CS0246).</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the error message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this is an error (true) or warning (false).</summary>
    public bool IsError { get; set; }

    /// <summary>Gets or sets the full diagnostic text.</summary>
    public string? DiagnosticText { get; set; }
}

/// <summary>
/// Represents the result of a build operation.
/// </summary>
public class BuildResult
{
    /// <summary>Gets or sets whether the build succeeded.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets the list of compilation errors.</summary>
    public List<CompilationIssue> Errors { get; set; } = new();

    /// <summary>Gets or sets the list of compilation warnings.</summary>
    public List<CompilationIssue> Warnings { get; set; } = new();

    /// <summary>Gets or sets the build log output.</summary>
    public string LogOutput { get; set; } = string.Empty;

    /// <summary>Gets or sets the build duration in milliseconds.</summary>
    public long DurationMs { get; set; }

    /// <summary>Gets or sets the timestamp of the build.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets the project that was built.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Gets or sets optional metadata about the build.</summary>
    public Dictionary<string, string> Metadata { get; set; } = new();

    /// <summary>Gets the error count.</summary>
    public int ErrorCount => Errors.Count;

    /// <summary>Gets the warning count.</summary>
    public int WarningCount => Warnings.Count;
}

/// <summary>
/// Represents a failed test with details.
/// </summary>
public class FailedTest
{
    /// <summary>Gets or sets the fully qualified test name.</summary>
    public string TestName { get; set; } = string.Empty;

    /// <summary>Gets or sets the failure message.</summary>
    public string FailureMessage { get; set; } = string.Empty;

    /// <summary>Gets or sets the stack trace.</summary>
    public string StackTrace { get; set; } = string.Empty;

    /// <summary>Gets or sets the test file path.</summary>
    public string? TestFilePath { get; set; }

    /// <summary>Gets or sets the line number where the test failed.</summary>
    public int? FailureLine { get; set; }

    /// <summary>Gets or sets the failure type (assertion, exception, timeout, etc.).</summary>
    public string FailureType { get; set; } = "Unknown";

    /// <summary>Gets or sets the execution duration in milliseconds.</summary>
    public long DurationMs { get; set; }
}

/// <summary>
/// Represents the result of a test run.
/// </summary>
public class TestResult
{
    /// <summary>Gets or sets whether all tests passed.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets the number of passed tests.</summary>
    public int PassedCount { get; set; }

    /// <summary>Gets or sets the number of failed tests.</summary>
    public int FailedCount { get; set; }

    /// <summary>Gets or sets the number of skipped tests.</summary>
    public int SkippedCount { get; set; }

    /// <summary>Gets or sets the list of failed tests with details.</summary>
    public List<FailedTest> FailedTests { get; set; } = new();

    /// <summary>Gets or sets the test execution log output.</summary>
    public string LogOutput { get; set; } = string.Empty;

    /// <summary>Gets or sets the total test execution duration in milliseconds.</summary>
    public long DurationMs { get; set; }

    /// <summary>Gets or sets the timestamp of the test run.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets the test project that was run.</summary>
    public string? TestProjectPath { get; set; }

    /// <summary>Gets the total test count.</summary>
    public int TotalCount => PassedCount + FailedCount + SkippedCount;
}

/// <summary>
/// Represents a proposed code fix for a failure.
/// </summary>
public class CodeFix
{
    /// <summary>Gets or sets the unique fix identifier.</summary>
    public string FixId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the file that needs to be modified.</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the original code snippet.</summary>
    public string OriginalCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the proposed fixed code.</summary>
    public string FixedCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the line number where the fix applies.</summary>
    public int LineNumber { get; set; }

    /// <summary>Gets or sets the reasoning for the fix.</summary>
    public string Reasoning { get; set; } = string.Empty;

    /// <summary>Gets or sets the confidence level (0-1) in this fix.</summary>
    public float Confidence { get; set; }

    /// <summary>Gets or sets which issue this fix addresses.</summary>
    public string AddressedIssue { get; set; } = string.Empty;

    /// <summary>Gets or sets when this fix was generated.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets the model used to generate this fix.</summary>
    public string? ModelUsed { get; set; }
}

/// <summary>
/// Represents the state of a self-healing attempt.
/// </summary>
public class SelfHealingAttempt
{
    /// <summary>Gets or sets the unique attempt identifier.</summary>
    public string AttemptId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the task ID this attempt is for.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the attempt number (1, 2, 3...).</summary>
    public int AttemptNumber { get; set; }

    /// <summary>Gets or sets the failure that triggered this healing attempt.</summary>
    public string FailureDescription { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this was a build failure or test failure.</summary>
    public string FailureType { get; set; } = "build";  // "build" or "test"

    /// <summary>Gets or sets the proposed fixes for this attempt.</summary>
    public List<CodeFix> ProposedFixes { get; set; } = new();

    /// <summary>Gets or sets which fixes were actually applied.</summary>
    public List<string> AppliedFixIds { get; set; } = new();

    /// <summary>Gets or sets the result after applying fixes.</summary>
    public BuildResult? BuildResultAfterFix { get; set; }

    public TestResult? TestResultAfterFix { get; set; }

    /// <summary>Gets or sets whether this attempt succeeded.</summary>
    public bool Succeeded { get; set; }

    /// <summary>Gets or sets when this attempt was created.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets when this attempt was completed.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Gets or sets the duration of this attempt in milliseconds.</summary>
    public long DurationMs => CompletedAt.HasValue
        ? (long)(CompletedAt.Value - CreatedAt).TotalMilliseconds
        : 0;
}
