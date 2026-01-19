using Microsoft.Extensions.Logging;
using DevAgent.Mcp;

namespace DevAgent.Build;

/// <summary>
/// Generates human-readable review comments using LLM.
/// </summary>
public interface IReviewCommentGenerator
{
    /// <summary>
    /// Generates a human-readable explanation for a review finding.
    /// </summary>
    /// <param name="finding">The review finding to explain.</param>
    /// <param name="context">Optional additional context about the code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Human-readable explanation.</returns>
    Task<string> GenerateCommentAsync(
        ReviewFinding finding,
        string? context = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Generates a summary of multiple findings.
    /// </summary>
    /// <param name="findings">List of findings to summarize.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summary of findings with recommendations.</returns>
    Task<string> GenerateSummaryAsync(
        List<ReviewFinding> findings,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of review comment generator using LLM.
/// </summary>
public class ReviewCommentGenerator : IReviewCommentGenerator
{
    private readonly ILogger<ReviewCommentGenerator> _logger;
    private readonly IMcpService _mcpService;

    public ReviewCommentGenerator(
        ILogger<ReviewCommentGenerator> logger,
        IMcpService mcpService)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _mcpService = mcpService ?? throw new ArgumentNullException(nameof(mcpService));
    }

    public async Task<string> GenerateCommentAsync(
        ReviewFinding finding,
        string? context = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Generating comment for finding: {RuleId} - {RuleName}",
            finding.RuleId, finding.RuleName);

        try
        {
            // Create context for MCP model selection
            var taskContext = new TaskContext
            {
                TaskId = $"review-{finding.FindingId}",
                AgentType = "code-review",
                TaskDescription = $"Generate explanation for: {finding.Message}",
                Complexity = finding.Severity == ReviewSeverity.Critical ? "high" : "medium",
                RequiredCapabilities = new() { "explanation", "code-understanding" }
            };

            // Select model via MCP (lower temperature for consistency)
            var modelDecision = await _mcpService.SelectModelAsync(taskContext);

            // Build prompt
            var prompt = BuildCommentPrompt(finding, context);

            // Generate comment (simulated - in production, call actual LLM)
            var comment = await SimulateCommentGeneration(prompt, finding);

            finding.Explanation = comment;
            _logger.LogInformation("Generated comment for finding {FindingId}", finding.FindingId);

            return comment;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate comment for finding {FindingId}", finding.FindingId);
            return GenerateDefaultComment(finding);
        }
    }

    public async Task<string> GenerateSummaryAsync(
        List<ReviewFinding> findings,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Generating summary for {FindingCount} findings", findings.Count);

        if (findings.Count == 0)
            return "✅ No issues found!";

        try
        {
            // Categorize findings
            var bySeverity = findings.GroupBy(f => f.Severity).ToList();
            var byCategory = findings.GroupBy(f => f.Category).ToList();

            // Build summary prompt
            var prompt = BuildSummaryPrompt(findings, bySeverity, byCategory);

            // Generate summary
            var summary = await SimulateSummaryGeneration(prompt, findings);

            return summary;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate summary");
            return GenerateDefaultSummary(findings);
        }
    }

    private string BuildCommentPrompt(ReviewFinding finding, string? context)
    {
        var prompt = $@"
Generate a clear, actionable review comment for the following code issue:

Issue: {finding.RuleName} ({finding.RuleId})
Category: {finding.Category}
Severity: {finding.Severity}
Message: {finding.Message}

Code:
{finding.CodeSnippet ?? "(No snippet available)"}

{(string.IsNullOrEmpty(context) ? "" : $"Context: {context}")}

Requirements:
- Explain WHY this is an issue (impact on maintainability, performance, security, etc.)
- Provide specific fix recommendation
- Use professional but friendly tone
- Keep it concise (2-3 sentences max)

Generate the review comment:
";
        return prompt;
    }

    private string BuildSummaryPrompt(
        List<ReviewFinding> findings,
        IGrouping<ReviewSeverity, ReviewFinding>[] bySeverity,
        IGrouping<IssueCategory, ReviewFinding>[] byCategory)
    {
        var prompt = $@"
Generate a professional code review summary for the following findings:

Total Issues: {findings.Count}
Critical: {bySeverity.FirstOrDefault(g => g.Key == ReviewSeverity.Critical)?.Count() ?? 0}
Warnings: {bySeverity.FirstOrDefault(g => g.Key == ReviewSeverity.Warning)?.Count() ?? 0}
Info: {bySeverity.FirstOrDefault(g => g.Key == ReviewSeverity.Info)?.Count() ?? 0}

By Category:
{string.Join("\n", byCategory.Select(g => $"- {g.Key}: {g.Count()}"))}

Top Issues:
{string.Join("\n", findings.Take(5).Select(f => $"- {f.RuleName}: {f.Message}"))}

Generate a brief, actionable summary that:
1. Highlights the most critical issues
2. Provides improvement priorities
3. Suggests next steps
4. Is positive but honest

Summary:
";
        return prompt;
    }

    private async Task<string> SimulateCommentGeneration(string prompt, ReviewFinding finding)
    {
        // Simulate LLM call - in production, this would call actual LLM
        return await Task.FromResult(GenerateContextualComment(finding));
    }

    private async Task<string> SimulateSummaryGeneration(
        string prompt,
        List<ReviewFinding> findings)
    {
        // Simulate LLM call - in production, this would call actual LLM
        return await Task.FromResult(GenerateContextualSummary(findings));
    }

    private string GenerateContextualComment(ReviewFinding finding)
    {
        return finding.RuleId switch
        {
            "DEAD001" => $"This empty method suggests incomplete implementation. Consider: (1) implementing the method body, (2) removing if not needed, or (3) using abstract/interface pattern.",

            "DEAD002" => $"The catch-all 'catch (Exception)' without a finally block may hide resource leaks. Add a finally block or use 'using' statements for proper cleanup.",

            "UNUSED001" => $"Variable '{finding.Message.Split('\'')[1]}' is never used after declaration. Remove it to reduce cognitive load, or prefix with '_' if intentional.",

            "NULL001" => $"Assigning a potentially null value (from ?. operator) to a non-nullable type could cause runtime issues. Use a null-coalescing operator (?? default) or defensive check.",

            "ASYNC001" => $"This async method has no await - it's not truly asynchronous. Either remove 'async' or add an await expression. The current code just adds overhead.",

            "ASYNC002" => $"Calling .Result or .Wait() on async methods causes deadlocks in certain contexts. Use async/await instead or ConfigureAwait(false).",

            "EXC001" => $"Empty catch block silently swallows exceptions, making bugs hard to debug. At minimum, log the exception or rethrow it.",

            "EXC002" => $"Catching the broad 'Exception' type can hide unexpected errors. Catch specific exception types (e.g., ArgumentException, IOException) instead.",

            "NAME001" => $"Public method names should follow PascalCase (e.g., 'GetUser' not 'getUser'). This improves consistency and follows C# conventions.",

            "NAME002" => $"Private field should start with underscore (e.g., '_{finding.Message.Split('\'')[1].ToLower()}') per C# conventions.",

            "SOLID001" => $"This class has many methods - sign of high complexity. Consider extracting related methods into separate classes.",

            "SOLID002" => $"Too many interfaces suggest the class has multiple responsibilities. Consider breaking it down or grouping interfaces.",

            "PERF001" => $"LINQ query in loop runs repeatedly. Move it outside the loop to cache the result.",

            "PERF002" => $"String concatenation in loop allocates memory each iteration. Use StringBuilder for better performance.",

            _ => $"{finding.Message} ({finding.RuleId}). {(finding.SuggestedFix ?? "Review the code to understand the issue.")}"
        };
    }

    private string GenerateContextualSummary(List<ReviewFinding> findings)
    {
        var criticalCount = findings.Count(f => f.Severity == ReviewSeverity.Critical);
        var warningCount = findings.Count(f => f.Severity == ReviewSeverity.Warning);
        var infoCount = findings.Count(f => f.Severity == ReviewSeverity.Info);
        var autoFixable = findings.Count(f => f.CanAutoFix);

        var summary = new System.Text.StringBuilder();
        summary.AppendLine($"## Code Review Summary");
        summary.AppendLine();

        if (criticalCount > 0)
        {
            summary.AppendLine($"🔴 **{criticalCount} Critical Issue(s)** - Must be fixed before merge");
            var criticalByCategory = findings
                .Where(f => f.Severity == ReviewSeverity.Critical)
                .GroupBy(f => f.Category);
            foreach (var group in criticalByCategory)
            {
                summary.AppendLine($"   - {group.Key}: {group.Count()} issue(s)");
            }
        }

        if (warningCount > 0)
        {
            summary.AppendLine($"🟡 **{warningCount} Warning(s)** - Should be addressed");
        }

        if (infoCount > 0)
        {
            summary.AppendLine($"🔵 **{infoCount} Info** - Nice-to-have improvements");
        }

        summary.AppendLine();
        summary.AppendLine($"✨ **{autoFixable} auto-fixable issue(s)** available");
        summary.AppendLine();
        summary.AppendLine("**Next Steps:**");
        summary.AppendLine("1. Review critical issues first");
        summary.AppendLine("2. Address warnings before merge");
        summary.AppendLine("3. Consider auto-fixing (see --autofix flag)");

        return summary.ToString();
    }

    private string GenerateDefaultComment(ReviewFinding finding)
    {
        return $"{finding.Message} " +
               $"(Category: {finding.Category}, Severity: {finding.Severity}). " +
               $"{(finding.SuggestedFix ?? "Please review and fix.")}";
    }

    private string GenerateDefaultSummary(List<ReviewFinding> findings)
    {
        var criticalCount = findings.Count(f => f.Severity == ReviewSeverity.Critical);
        var warningCount = findings.Count(f => f.Severity == ReviewSeverity.Warning);

        return $"Code review found {findings.Count} issues: " +
               $"{criticalCount} critical, {warningCount} warnings. " +
               $"Please address critical issues before merging.";
    }
}
