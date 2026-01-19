namespace DevAgent.Build;

/// <summary>
/// Severity levels for code review findings.
/// </summary>
public enum ReviewSeverity
{
    /// <summary>Informational - nice to have improvements.</summary>
    Info = 0,

    /// <summary>Warning - should be addressed but not blocking.</summary>
    Warning = 1,

    /// <summary>Critical - must be fixed before merge.</summary>
    Critical = 2
}

/// <summary>
/// Category of code issue detected.
/// </summary>
public enum IssueCategory
{
    /// <summary>Code that could be improved for clarity.</summary>
    CodeSmell,

    /// <summary>Commonly known problematic patterns.</summary>
    AntiPattern,

    /// <summary>Potential performance degradation.</summary>
    PerformanceRisk,

    /// <summary>Potential security vulnerability.</summary>
    SecurityIssue,

    /// <summary>Violates architectural principles.</summary>
    ArchitecturalViolation,

    /// <summary>Naming convention violation.</summary>
    NamingConvention,

    /// <summary>SOLID principle violation.</summary>
    SolidViolation,

    /// <summary>Dead or unused code.</summary>
    DeadCode,

    /// <summary>Null reference or nullability issue.</summary>
    NullabilityIssue,

    /// <summary>Async/await misuse.</summary>
    AsyncMisuse,

    /// <summary>Exception handling gap.</summary>
    ExceptionHandling,

    /// <summary>SQL injection or database risk.</summary>
    SqlInjectionRisk
}

/// <summary>
/// Represents a single code review finding.
/// </summary>
public class ReviewFinding
{
    /// <summary>Gets or sets the unique finding identifier.</summary>
    public string FindingId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the file where the issue was found.</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the line number where the issue starts.</summary>
    public int LineNumber { get; set; }

    /// <summary>Gets or sets the column number where the issue starts.</summary>
    public int ColumnNumber { get; set; }

    /// <summary>Gets or sets the severity of the issue.</summary>
    public ReviewSeverity Severity { get; set; }

    /// <summary>Gets or sets the category of the issue.</summary>
    public IssueCategory Category { get; set; }

    /// <summary>Gets or sets the rule ID or code that was violated.</summary>
    public string RuleId { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable rule name.</summary>
    public string RuleName { get; set; } = string.Empty;

    /// <summary>Gets or sets the issue message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets the affected code snippet.</summary>
    public string? CodeSnippet { get; set; }

    /// <summary>Gets or sets the suggested fix.</summary>
    public string? SuggestedFix { get; set; }

    /// <summary>Gets or sets whether this issue can be auto-fixed.</summary>
    public bool CanAutoFix { get; set; }

    /// <summary>Gets or sets the LLM-generated explanation of why this matters.</summary>
    public string? Explanation { get; set; }

    /// <summary>Gets or sets when this finding was created.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets optional metadata.</summary>
    public Dictionary<string, string> Metadata { get; set; } = new();
}

/// <summary>
/// Represents the complete result of a code review.
/// </summary>
public class CodeReviewResult
{
    /// <summary>Gets or sets the unique review identifier.</summary>
    public string ReviewId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the task ID this review is for.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the files that were reviewed.</summary>
    public List<string> ReviewedFiles { get; set; } = new();

    /// <summary>Gets or sets all findings from the review.</summary>
    public List<ReviewFinding> Findings { get; set; } = new();

    /// <summary>Gets or sets the review duration in milliseconds.</summary>
    public long DurationMs { get; set; }

    /// <summary>Gets or sets the timestamp of the review.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets the total number of findings.</summary>
    public int TotalFindings => Findings.Count;

    /// <summary>Gets the number of critical findings.</summary>
    public int CriticalCount => Findings.Count(f => f.Severity == ReviewSeverity.Critical);

    /// <summary>Gets the number of warnings.</summary>
    public int WarningCount => Findings.Count(f => f.Severity == ReviewSeverity.Warning);

    /// <summary>Gets the number of informational findings.</summary>
    public int InfoCount => Findings.Count(f => f.Severity == ReviewSeverity.Info);

    /// <summary>Gets the number of auto-fixable findings.</summary>
    public int AutoFixableCount => Findings.Count(f => f.CanAutoFix);
}

/// <summary>
/// Represents quality gate evaluation results.
/// </summary>
public class QualityGateResult
{
    /// <summary>Gets or sets the unique result identifier.</summary>
    public string ResultId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the quality gate passed.</summary>
    public bool Passed { get; set; }

    /// <summary>Gets or sets the code review result that was evaluated.</summary>
    public CodeReviewResult? ReviewResult { get; set; }

    /// <summary>Gets or sets violations of the quality gate rules.</summary>
    public List<QualityGateViolation> Violations { get; set; } = new();

    /// <summary>Gets or sets the timestamp of evaluation.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets or sets optional metadata about the gate evaluation.</summary>
    public Dictionary<string, object> Metadata { get; set; } = new();
}

/// <summary>
/// Represents a single quality gate rule violation.
/// </summary>
public class QualityGateViolation
{
    /// <summary>Gets or sets the rule name (e.g., "NoCriticalIssues").</summary>
    public string RuleName { get; set; } = string.Empty;

    /// <summary>Gets or sets the violation message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets the expected value (e.g., "0 critical issues").</summary>
    public string Expected { get; set; } = string.Empty;

    /// <summary>Gets or sets the actual value (e.g., "3 critical issues").</summary>
    public string Actual { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this violation is blocking.</summary>
    public bool IsBlocking { get; set; }
}

/// <summary>
/// Represents an auto-fix action applied to code.
/// </summary>
public class AutoFixAction
{
    /// <summary>Gets or sets the unique action identifier.</summary>
    public string ActionId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the finding that was fixed.</summary>
    public ReviewFinding Finding { get; set; } = null!;

    /// <summary>Gets or sets the file that was modified.</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the original code before the fix.</summary>
    public string OriginalCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the fixed code after the fix.</summary>
    public string FixedCode { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the fix was successfully applied.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets any error message if the fix failed.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets or sets when this fix was applied.</summary>
    public DateTime AppliedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Represents the results of applying auto-fixes.
/// </summary>
public class AutoFixResults
{
    /// <summary>Gets or sets the unique result identifier.</summary>
    public string ResultId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the code review result that was fixed.</summary>
    public CodeReviewResult ReviewResult { get; set; } = null!;

    /// <summary>Gets or sets the list of fixes applied.</summary>
    public List<AutoFixAction> FixesApplied { get; set; } = new();

    /// <summary>Gets or sets whether all fixes were successful.</summary>
    public bool AllSuccessful { get; set; }

    /// <summary>Gets or sets the timestamp of the fix operation.</summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>Gets the number of successful fixes.</summary>
    public int SuccessfulCount => FixesApplied.Count(f => f.Success);

    /// <summary>Gets the number of failed fixes.</summary>
    public int FailedCount => FixesApplied.Count(f => !f.Success);
}
