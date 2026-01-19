using Microsoft.Extensions.Logging;

namespace DevAgent.Build;

/// <summary>
/// Evaluates code quality against defined gates/rules.
/// </summary>
public interface IQualityGateEvaluator
{
    /// <summary>
    /// Evaluates whether code passes quality gates.
    /// </summary>
    /// <param name="reviewResult">The code review result to evaluate.</param>
    /// <returns>QualityGateResult with pass/fail and violations.</returns>
    QualityGateResult Evaluate(CodeReviewResult reviewResult);

    /// <summary>
    /// Gets the rules that will be evaluated.
    /// </summary>
    /// <returns>List of quality gate rules.</returns>
    List<QualityGateRule> GetRules();
}

/// <summary>
/// Represents a single quality gate rule.
/// </summary>
public class QualityGateRule
{
    /// <summary>Gets or sets the rule name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the rule description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this rule is blocking (prevents merge if violated).</summary>
    public bool IsBlocking { get; set; }

    /// <summary>Gets or sets the evaluation function.</summary>
    public Func<CodeReviewResult, QualityGateViolation?> Evaluate { get; set; } = null!;
}

/// <summary>
/// Implementation of QualityGateEvaluator.
/// </summary>
public class QualityGateEvaluator : IQualityGateEvaluator
{
    private readonly ILogger<QualityGateEvaluator> _logger;
    private readonly List<QualityGateRule> _rules;

    public QualityGateEvaluator(ILogger<QualityGateEvaluator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _rules = InitializeRules();
    }

    public QualityGateResult Evaluate(CodeReviewResult reviewResult)
    {
        _logger.LogInformation("Evaluating quality gates for task {TaskId}", reviewResult.TaskId);

        var result = new QualityGateResult
        {
            TaskId = reviewResult.TaskId,
            ReviewResult = reviewResult
        };

        // Run all rules
        foreach (var rule in _rules)
        {
            _logger.LogDebug("Evaluating rule: {RuleName}", rule.Name);

            var violation = rule.Evaluate(reviewResult);
            if (violation != null)
            {
                violation.IsBlocking = rule.IsBlocking;
                result.Violations.Add(violation);
                _logger.LogWarning("Gate violation: {RuleName} - {Message}",
                    rule.Name, violation.Message);
            }
        }

        // Determine if passed
        result.Passed = result.Violations.Count == 0 ||
            !result.Violations.Any(v => v.IsBlocking);

        _logger.LogInformation(
            "Quality gate evaluation: {Status} ({ViolationCount} violations)",
            result.Passed ? "PASSED" : "FAILED",
            result.Violations.Count);

        return result;
    }

    public List<QualityGateRule> GetRules()
    {
        return _rules.ToList();
    }

    private List<QualityGateRule> InitializeRules()
    {
        return new()
        {
            // Rule 1: No critical issues allowed
            new QualityGateRule
            {
                Name = "NoCriticalIssues",
                Description = "No critical severity issues are allowed.",
                IsBlocking = true,
                Evaluate = result =>
                {
                    var criticalCount = result.CriticalCount;
                    return criticalCount > 0
                        ? new QualityGateViolation
                        {
                            RuleName = "NoCriticalIssues",
                            Message = $"Found {criticalCount} critical issue(s).",
                            Expected = "0 critical issues",
                            Actual = $"{criticalCount} critical issues"
                        }
                        : null;
                }
            },

            // Rule 2: Max 5 warnings
            new QualityGateRule
            {
                Name = "MaxWarnings",
                Description = "Maximum 5 warning-level issues.",
                IsBlocking = true,
                Evaluate = result =>
                {
                    var warningCount = result.WarningCount;
                    const int maxWarnings = 5;
                    return warningCount > maxWarnings
                        ? new QualityGateViolation
                        {
                            RuleName = "MaxWarnings",
                            Message = $"Found {warningCount} warnings (max allowed: {maxWarnings}).",
                            Expected = $"≤ {maxWarnings} warnings",
                            Actual = $"{warningCount} warnings"
                        }
                        : null;
                }
            },

            // Rule 3: Zero security violations
            new QualityGateRule
            {
                Name = "NoSecurityIssues",
                Description = "Zero security-related violations.",
                IsBlocking = true,
                Evaluate = result =>
                {
                    var securityIssues = result.Findings
                        .Count(f => f.Category == IssueCategory.SecurityIssue);
                    return securityIssues > 0
                        ? new QualityGateViolation
                        {
                            RuleName = "NoSecurityIssues",
                            Message = $"Found {securityIssues} security issue(s).",
                            Expected = "0 security issues",
                            Actual = $"{securityIssues} security issues"
                        }
                        : null;
                }
            },

            // Rule 4: No sync-over-async anti-pattern
            new QualityGateRule
            {
                Name = "NoSyncOverAsync",
                Description = "No sync-over-async anti-pattern.",
                IsBlocking = true,
                Evaluate = result =>
                {
                    var syncOverAsync = result.Findings
                        .Where(f => f.RuleId == "ASYNC002")
                        .ToList();
                    return syncOverAsync.Count > 0
                        ? new QualityGateViolation
                        {
                            RuleName = "NoSyncOverAsync",
                            Message = $"Found {syncOverAsync.Count} sync-over-async issue(s).",
                            Expected = "0 deadlock risks",
                            Actual = $"{syncOverAsync.Count} deadlock risks"
                        }
                        : null;
                }
            },

            // Rule 5: No empty exception handlers
            new QualityGateRule
            {
                Name = "NoEmptyExceptionHandlers",
                Description = "No empty exception catch blocks.",
                IsBlocking = true,
                Evaluate = result =>
                {
                    var emptyHandlers = result.Findings
                        .Where(f => f.RuleId == "EXC001")
                        .ToList();
                    return emptyHandlers.Count > 0
                        ? new QualityGateViolation
                        {
                            RuleName = "NoEmptyExceptionHandlers",
                            Message = $"Found {emptyHandlers.Count} empty exception handler(s).",
                            Expected = "0 empty handlers",
                            Actual = $"{emptyHandlers.Count} empty handlers"
                        }
                        : null;
                }
            },

            // Rule 6: Business domain compliance (soft gate)
            new QualityGateRule
            {
                Name = "BusinessDomainCompliance",
                Description = "Code follows business domain conventions.",
                IsBlocking = false,  // Warning only
                Evaluate = result =>
                {
                    var architectureViolations = result.Findings
                        .Count(f => f.Category == IssueCategory.ArchitecturalViolation);
                    return architectureViolations > 3
                        ? new QualityGateViolation
                        {
                            RuleName = "BusinessDomainCompliance",
                            Message = $"Found {architectureViolations} architectural violation(s).",
                            Expected = "≤ 3 architectural violations",
                            Actual = $"{architectureViolations} architectural violations"
                        }
                        : null;
                }
            },

            // Rule 7: Performance thresholds
            new QualityGateRule
            {
                Name = "PerformanceThresholds",
                Description = "Code meets performance standards.",
                IsBlocking = false,  // Warning only
                Evaluate = result =>
                {
                    var performanceIssues = result.Findings
                        .Count(f => f.Category == IssueCategory.PerformanceRisk &&
                                  f.Severity == ReviewSeverity.Critical);
                    return performanceIssues > 0
                        ? new QualityGateViolation
                        {
                            RuleName = "PerformanceThresholds",
                            Message = $"Found {performanceIssues} critical performance issue(s).",
                            Expected = "0 critical performance issues",
                            Actual = $"{performanceIssues} critical performance issues"
                        }
                        : null;
                }
            },

            // Rule 8: Naming conventions compliance
            new QualityGateRule
            {
                Name = "NamingCompliance",
                Description = "Code follows naming conventions.",
                IsBlocking = false,  // Warning only
                Evaluate = result =>
                {
                    var namingIssues = result.Findings
                        .Count(f => f.Category == IssueCategory.NamingConvention);
                    return namingIssues > 10
                        ? new QualityGateViolation
                        {
                            RuleName = "NamingCompliance",
                            Message = $"Found {namingIssues} naming convention violations.",
                            Expected = "≤ 10 naming issues",
                            Actual = $"{namingIssues} naming issues"
                        }
                        : null;
                }
            }
        };
    }
}
