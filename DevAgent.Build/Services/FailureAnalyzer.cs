using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DevAgent.Build;

/// <summary>
/// Analyzes build and test failures to provide structured information for debugging.
/// </summary>
public interface IFailureAnalyzer
{
    /// <summary>
    /// Analyzes a build failure and returns structured data for fixing.
    /// </summary>
    /// <param name="buildResult">The failed build result.</param>
    /// <returns>Analysis including root causes and affected files.</returns>
    FailureAnalysis AnalyzeBuildFailure(BuildResult buildResult);

    /// <summary>
    /// Analyzes a test failure and returns structured data for fixing.
    /// </summary>
    /// <param name="testResult">The failed test result.</param>
    /// <returns>Analysis including test categories and common patterns.</returns>
    FailureAnalysis AnalyzeTestFailure(TestResult testResult);

    /// <summary>
    /// Categorizes an error code to determine fix difficulty and approach.
    /// </summary>
    /// <param name="errorCode">The compiler error code (e.g., CS0246).</param>
    /// <returns>Category and recommended fix approach.</returns>
    ErrorCategory CategorizeError(string errorCode);
}

/// <summary>
/// Represents an analysis of a failure.
/// </summary>
public class FailureAnalysis
{
    /// <summary>Gets or sets the primary root cause.</summary>
    public string RootCause { get; set; } = string.Empty;

    /// <summary>Gets or sets the severity (low, medium, high, critical).</summary>
    public string Severity { get; set; } = "medium";

    /// <summary>Gets or sets the affected files.</summary>
    public List<string> AffectedFiles { get; set; } = new();

    /// <summary>Gets or sets common error patterns detected.</summary>
    public List<ErrorPattern> ErrorPatterns { get; set; } = new();

    /// <summary>Gets or sets suggested fix approaches.</summary>
    public List<string> SuggestedApproaches { get; set; } = new();

    /// <summary>Gets or sets whether this is a simple/quick fix.</summary>
    public bool IsQuickFix { get; set; }

    /// <summary>Gets or sets the model temperature for debugging (lower = more focused).</summary>
    public float RecommendedTemperature { get; set; } = 0.3f;

    /// <summary>Gets or sets recommended max tokens for the fix.</summary>
    public int RecommendedMaxTokens { get; set; } = 2048;
}

/// <summary>
/// Represents an error pattern detected in failures.
/// </summary>
public class ErrorPattern
{
    /// <summary>Gets or sets the pattern name (e.g., "MissingUsing", "NullReference").</summary>
    public string PatternName { get; set; } = string.Empty;

    /// <summary>Gets or sets the count of this pattern detected.</summary>
    public int Count { get; set; }

    /// <summary>Gets or sets the error codes matching this pattern.</summary>
    public List<string> ErrorCodes { get; set; } = new();
}

/// <summary>
/// Categorizes error codes.
/// </summary>
public class ErrorCategory
{
    /// <summary>Gets or sets the category name.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Gets or sets the fix difficulty (easy, medium, hard).</summary>
    public string Difficulty { get; set; } = "medium";

    /// <summary>Gets or sets common fix patterns for this category.</summary>
    public List<string> CommonFixes { get; set; } = new();

    /// <summary>Gets or sets whether this typically requires refactoring.</summary>
    public bool RequiresRefactoring { get; set; }
}

/// <summary>
/// Implementation of failure analyzer.
/// </summary>
public class FailureAnalyzer : IFailureAnalyzer
{
    private readonly ILogger<FailureAnalyzer> _logger;

    // Error code categories
    private static readonly Dictionary<string, ErrorCategory> ErrorCodeCategories = new()
    {
        // Syntax errors
        { "CS1002", new ErrorCategory { Category = "Syntax", Difficulty = "easy", CommonFixes = new() { "Add missing semicolon", "Fix bracket mismatch" } } },
        { "CS1003", new ErrorCategory { Category = "Syntax", Difficulty = "easy", CommonFixes = new() { "Expected keyword or identifier" } } },

        // Type errors
        { "CS0246", new ErrorCategory { Category = "Missing Reference", Difficulty = "easy", CommonFixes = new() { "Add using statement", "Fix namespace" } } },
        { "CS0103", new ErrorCategory { Category = "Undefined Symbol", Difficulty = "easy", CommonFixes = new() { "Check spelling", "Add using statement" } } },

        // Type mismatch
        { "CS0029", new ErrorCategory { Category = "Type Mismatch", Difficulty = "medium", CommonFixes = new() { "Cast to correct type", "Use conversion method" } } },
        { "CS0266", new ErrorCategory { Category = "Invalid Cast", Difficulty = "medium", CommonFixes = new() { "Use explicit cast", "Check type hierarchy" } } },

        // Method/property errors
        { "CS0117", new ErrorCategory { Category = "Missing Member", Difficulty = "medium", CommonFixes = new() { "Check member name", "Use correct type" } } },
        { "CS0111", new ErrorCategory { Category = "Member Already Exists", Difficulty = "easy", CommonFixes = new() { "Remove duplicate", "Rename member" } } },

        // Null reference
        { "CS8600", new ErrorCategory { Category = "Potential Null", Difficulty = "medium", CommonFixes = new() { "Add null check", "Use ?. operator" } } },
        { "CS8602", new ErrorCategory { Category = "Null Reference", Difficulty = "easy", CommonFixes = new() { "Add null check", "Check for null first" } } },
    };

    public FailureAnalyzer(ILogger<FailureAnalyzer> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public FailureAnalysis AnalyzeBuildFailure(BuildResult buildResult)
    {
        _logger.LogInformation("Analyzing build failure: {ErrorCount} errors, {WarningCount} warnings",
            buildResult.ErrorCount, buildResult.WarningCount);

        var analysis = new FailureAnalysis();

        if (buildResult.Errors.Count == 0)
        {
            analysis.RootCause = "Build succeeded but result marked as failed";
            analysis.Severity = "low";
            analysis.IsQuickFix = true;
            return analysis;
        }

        // Determine severity
        analysis.Severity = buildResult.ErrorCount > 5 ? "critical" : buildResult.ErrorCount > 3 ? "high" : "medium";

        // Get affected files
        analysis.AffectedFiles = buildResult.Errors
            .Select(e => e.FilePath)
            .Distinct()
            .ToList();

        // Analyze patterns
        AnalyzeErrorPatterns(buildResult.Errors, analysis);

        // Determine root cause from first error
        if (buildResult.Errors.Count > 0)
        {
            var firstError = buildResult.Errors[0];
            analysis.RootCause = $"{firstError.Code}: {firstError.Message}";

            // Is this a quick fix?
            var category = CategorizeError(firstError.Code);
            analysis.IsQuickFix = category.Difficulty == "easy";

            // Add suggested approaches
            analysis.SuggestedApproaches.AddRange(category.CommonFixes);
        }

        return analysis;
    }

    public FailureAnalysis AnalyzeTestFailure(TestResult testResult)
    {
        _logger.LogInformation("Analyzing test failure: {FailedCount} failed tests", testResult.FailedCount);

        var analysis = new FailureAnalysis();

        if (testResult.FailedTests.Count == 0)
        {
            analysis.RootCause = "Test run failed with no specific test failures";
            analysis.Severity = "high";
            return analysis;
        }

        // Determine severity
        analysis.Severity = testResult.FailedCount > 10 ? "critical" : testResult.FailedCount > 5 ? "high" : "medium";

        // Get affected test files
        analysis.AffectedFiles = testResult.FailedTests
            .Where(t => !string.IsNullOrEmpty(t.TestFilePath))
            .Select(t => t.TestFilePath!)
            .Distinct()
            .ToList();

        // Analyze failure patterns
        var failureTypeCount = new Dictionary<string, int>();
        foreach (var failedTest in testResult.FailedTests)
        {
            if (!failureTypeCount.ContainsKey(failedTest.FailureType))
                failureTypeCount[failedTest.FailureType] = 0;
            failureTypeCount[failedTest.FailureType]++;
        }

        foreach (var kvp in failureTypeCount)
        {
            analysis.ErrorPatterns.Add(new ErrorPattern
            {
                PatternName = kvp.Key,
                Count = kvp.Value
            });
        }

        // Root cause from first failure
        if (testResult.FailedTests.Count > 0)
        {
            var firstFailure = testResult.FailedTests[0];
            analysis.RootCause = $"{firstFailure.TestName}: {firstFailure.FailureMessage}";

            // Test failures often need temperature boost and refactoring
            analysis.RecommendedTemperature = 0.4f;
            analysis.RecommendedMaxTokens = 3000;

            // Suggest approaches based on failure type
            if (firstFailure.FailureType.Contains("NullReference", StringComparison.OrdinalIgnoreCase))
            {
                analysis.SuggestedApproaches.Add("Add null checks");
                analysis.SuggestedApproaches.Add("Use defensive programming");
            }
            else if (firstFailure.FailureType.Contains("Timeout", StringComparison.OrdinalIgnoreCase))
            {
                analysis.SuggestedApproaches.Add("Optimize performance");
                analysis.SuggestedApproaches.Add("Review algorithm complexity");
            }
            else
            {
                analysis.SuggestedApproaches.Add("Review test expectations");
                analysis.SuggestedApproaches.Add("Check test data setup");
            }
        }

        return analysis;
    }

    public ErrorCategory CategorizeError(string errorCode)
    {
        if (ErrorCodeCategories.TryGetValue(errorCode, out var category))
        {
            return category;
        }

        // Default categorization
        return new ErrorCategory
        {
            Category = "Unknown",
            Difficulty = "medium",
            CommonFixes = new() { "Review error message", "Check documentation" }
        };
    }

    private void AnalyzeErrorPatterns(List<CompilationIssue> errors, FailureAnalysis analysis)
    {
        var errorCodeGroups = errors.GroupBy(e => e.Code);

        foreach (var group in errorCodeGroups)
        {
            var pattern = new ErrorPattern
            {
                PatternName = GetPatternName(group.Key),
                Count = group.Count(),
                ErrorCodes = new() { group.Key }
            };

            analysis.ErrorPatterns.Add(pattern);
        }

        // Sort by count (most common first)
        analysis.ErrorPatterns = analysis.ErrorPatterns
            .OrderByDescending(p => p.Count)
            .ToList();
    }

    private string GetPatternName(string errorCode)
    {
        return errorCode switch
        {
            "CS0246" => "MissingUsing",
            "CS0103" => "UndefinedName",
            "CS0029" => "TypeMismatch",
            "CS0266" => "InvalidCast",
            "CS0117" => "NoMember",
            "CS8600" => "PotentialNull",
            "CS8602" => "NullReference",
            _ => $"Error{errorCode}"
        };
    }
}
