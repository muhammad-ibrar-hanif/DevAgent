using Microsoft.Extensions.Logging;
using DevAgent.Build;

namespace DevAgent.Orchestrator;

/// <summary>
/// Extended result that includes code review results.
/// </summary>
public class TaskExecutionResultWithReview
{
    /// <summary>Gets or sets the task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the final status (success, failed, quality_gate_failed, etc.).</summary>
    public string Status { get; set; } = "unknown";

    /// <summary>Gets or sets the code generation output.</summary>
    public string? CodeOutput { get; set; }

    /// <summary>Gets or sets the final build result.</summary>
    public BuildResult? FinalBuildResult { get; set; }

    /// <summary>Gets or sets the final test result.</summary>
    public TestResult? FinalTestResult { get; set; }

    /// <summary>Gets or sets the code review result.</summary>
    public CodeReviewResult? ReviewResult { get; set; }

    /// <summary>Gets or sets the quality gate result.</summary>
    public QualityGateResult? QualityGateResult { get; set; }

    /// <summary>Gets or sets the auto-fix results.</summary>
    public AutoFixResults? AutoFixResults { get; set; }

    /// <summary>Gets or sets the healing attempts made.</summary>
    public List<SelfHealingAttempt> HealingAttempts { get; set; } = new();

    /// <summary>Gets or sets the total execution duration in milliseconds.</summary>
    public long TotalDurationMs { get; set; }

    /// <summary>Gets or sets whether the task ultimately succeeded.</summary>
    public bool Succeeded => Status == "success";
}

/// <summary>
/// Orchestrator that includes code review and quality gate stages.
/// </summary>
public interface ICodeReviewOrchestrator
{
    /// <summary>
    /// Executes full pipeline: build → test → review → quality gates → auto-fix (if needed).
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="projectPath">Project path for review.</param>
    /// <param name="buildResult">Pre-existing build result.</param>
    /// <param name="testResult">Pre-existing test result.</param>
    /// <param name="reviewAgent">The review agent.</param>
    /// <param name="gateEvaluator">The quality gate evaluator.</param>
    /// <param name="autoFixEngine">The auto-fix engine.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete result with review information.</returns>
    Task<TaskExecutionResultWithReview> RunCodeReviewPipelineAsync(
        string taskId,
        string projectPath,
        BuildResult buildResult,
        TestResult testResult,
        IReviewAgent reviewAgent,
        IQualityGateEvaluator gateEvaluator,
        IAutoFixEngine autoFixEngine,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of code review orchestrator.
/// </summary>
public class CodeReviewOrchestrator : ICodeReviewOrchestrator
{
    private readonly ILogger<CodeReviewOrchestrator> _logger;

    public CodeReviewOrchestrator(ILogger<CodeReviewOrchestrator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<TaskExecutionResultWithReview> RunCodeReviewPipelineAsync(
        string taskId,
        string projectPath,
        BuildResult buildResult,
        TestResult testResult,
        IReviewAgent reviewAgent,
        IQualityGateEvaluator gateEvaluator,
        IAutoFixEngine autoFixEngine,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting code review pipeline for task {TaskId}", taskId);

        var result = new TaskExecutionResultWithReview { TaskId = taskId };
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // Phase 1: Build succeeded check
            if (!buildResult.Success)
            {
                _logger.LogError("Build failed - skipping review");
                result.Status = "build_failed";
                result.FinalBuildResult = buildResult;
                stopwatch.Stop();
                result.TotalDurationMs = stopwatch.ElapsedMilliseconds;
                return result;
            }

            result.FinalBuildResult = buildResult;

            // Phase 2: Test succeeded check
            if (!testResult.Success)
            {
                _logger.LogError("Tests failed - skipping review");
                result.Status = "tests_failed";
                result.FinalTestResult = testResult;
                stopwatch.Stop();
                result.TotalDurationMs = stopwatch.ElapsedMilliseconds;
                return result;
            }

            result.FinalTestResult = testResult;

            // Phase 3: Code Review
            _logger.LogInformation("Phase 3: Running code review");
            var reviewResult = await reviewAgent.ReviewCodeAsync(projectPath, cancellationToken: cancellationToken);
            result.ReviewResult = reviewResult;

            _logger.LogInformation(
                "Review completed: {TotalFindings} findings ({CriticalCount} critical, {WarningCount} warnings)",
                reviewResult.TotalFindings, reviewResult.CriticalCount, reviewResult.WarningCount);

            // Phase 4: Quality Gates
            _logger.LogInformation("Phase 4: Evaluating quality gates");
            var gateResult = gateEvaluator.Evaluate(reviewResult);
            result.QualityGateResult = gateResult;

            if (!gateResult.Passed)
            {
                _logger.LogWarning("Quality gates failed: {ViolationCount} violations",
                    gateResult.Violations.Count);

                foreach (var violation in gateResult.Violations)
                {
                    _logger.LogWarning("Gate violation: {RuleName} - {Message}",
                        violation.RuleName, violation.Message);
                }

                // Check if only non-blocking violations
                var blockingViolations = gateResult.Violations.Where(v => v.IsBlocking).ToList();
                if (blockingViolations.Count > 0)
                {
                    result.Status = "quality_gate_failed";
                    stopwatch.Stop();
                    result.TotalDurationMs = stopwatch.ElapsedMilliseconds;
                    return result;
                }
            }

            // Phase 5: Auto-fix (if there are auto-fixable issues)
            var autoFixable = reviewResult.Findings.Where(f => f.CanAutoFix).ToList();
            if (autoFixable.Count > 0)
            {
                _logger.LogInformation("Phase 5: Applying auto-fixes ({FixableCount} issues)", autoFixable.Count);
                var fixResults = await autoFixEngine.ApplyAutoFixesAsync(projectPath, autoFixable, cancellationToken);
                result.AutoFixResults = fixResults;

                if (fixResults.AllSuccessful)
                {
                    _logger.LogInformation("Auto-fixes applied successfully: {SuccessCount} fixes",
                        fixResults.SuccessfulCount);
                }
                else
                {
                    _logger.LogWarning("Some auto-fixes failed: {SuccessCount} successful, {FailedCount} failed",
                        fixResults.SuccessfulCount, fixResults.FailedCount);
                }
            }
            else
            {
                _logger.LogInformation("No auto-fixable issues found");
            }

            result.Status = "success";
            _logger.LogInformation("Code review pipeline completed successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception in code review pipeline");
            result.Status = "error";
        }

        stopwatch.Stop();
        result.TotalDurationMs = stopwatch.ElapsedMilliseconds;

        return result;
    }
}
