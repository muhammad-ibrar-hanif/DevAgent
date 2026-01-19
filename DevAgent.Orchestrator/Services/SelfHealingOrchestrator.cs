using Microsoft.Extensions.Logging;
using DevAgent.Build;
using DevAgent.Mcp;
using DevAgent.Memory;

namespace DevAgent.Orchestrator;

/// <summary>
/// Orchestrates the self-healing build/test/debug workflow.
/// Coordinates between BuildAgent, TestAgent, and DebugAgent to automatically fix issues.
/// </summary>
public interface ISelfHealingOrchestrator
{
    /// <summary>
    /// Executes a code generation task with automatic build/test/fix cycle.
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="agent">The code generation agent.</param>
    /// <param name="buildAgent">The build agent.</param>
    /// <param name="testAgent">The test agent.</param>
    /// <param name="input">Task input.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>TaskExecutionResult with final build/test status.</returns>
    Task<TaskExecutionResult> ExecuteWithSelfHealingAsync(
        string taskId,
        IAgent agent,
        IBuildAgent buildAgent,
        ITestAgent testAgent,
        AgentTaskInput input,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Result of a task execution with self-healing.
/// </summary>
public class TaskExecutionResult
{
    /// <summary>Gets or sets the task ID.</summary>
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Gets or sets the final status (success, failed, max_retries).</summary>
    public string Status { get; set; } = "unknown";

    /// <summary>Gets or sets the code generation output.</summary>
    public string? CodeOutput { get; set; }

    /// <summary>Gets or sets the final build result.</summary>
    public BuildResult? FinalBuildResult { get; set; }

    /// <summary>Gets or sets the final test result.</summary>
    public TestResult? FinalTestResult { get; set; }

    /// <summary>Gets or sets the healing attempts made.</summary>
    public List<SelfHealingAttempt> HealingAttempts { get; set; } = new();

    /// <summary>Gets or sets the total execution duration in milliseconds.</summary>
    public long TotalDurationMs { get; set; }

    /// <summary>Gets or sets whether the task ultimately succeeded.</summary>
    public bool Succeeded => Status == "success";
}

/// <summary>
/// Implementation of self-healing orchestrator.
/// </summary>
public class SelfHealingOrchestrator : ISelfHealingOrchestrator
{
    private readonly ILogger<SelfHealingOrchestrator> _logger;
    private readonly IFailureAnalyzer _failureAnalyzer;
    private readonly IMcpService _mcpService;
    private readonly IMemoryRepository _memoryRepository;

    private const int MaxRetries = 3;
    private const int MaxTestRetries = 2;

    public SelfHealingOrchestrator(
        ILogger<SelfHealingOrchestrator> logger,
        IFailureAnalyzer failureAnalyzer,
        IMcpService mcpService,
        IMemoryRepository memoryRepository)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _failureAnalyzer = failureAnalyzer ?? throw new ArgumentNullException(nameof(failureAnalyzer));
        _mcpService = mcpService ?? throw new ArgumentNullException(nameof(mcpService));
        _memoryRepository = memoryRepository ?? throw new ArgumentNullException(nameof(memoryRepository));
    }

    public async Task<TaskExecutionResult> ExecuteWithSelfHealingAsync(
        string taskId,
        IAgent agent,
        IBuildAgent buildAgent,
        ITestAgent testAgent,
        AgentTaskInput input,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting self-healing execution for task {TaskId}", taskId);

        var result = new TaskExecutionResult { TaskId = taskId };
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // Phase 1: Generate code
            _logger.LogInformation("Phase 1: Generating code with {AgentType}", agent.GetType().Name);
            var codeOutput = await agent.ExecuteAsync(taskId, input, cancellationToken);
            result.CodeOutput = codeOutput?.ToString();

            // Phase 2: Build
            var buildResult = await buildAgent.BuildAsync(input.ProjectPath ?? ".", "Debug", cancellationToken);
            result.FinalBuildResult = buildResult;

            if (!buildResult.Success)
            {
                _logger.LogWarning("Initial build failed with {ErrorCount} errors", buildResult.ErrorCount);
                
                // Phase 3: Self-heal build failures
                var healingResult = await HealBuildFailuresAsync(
                    taskId, agent, buildAgent, buildResult, input, cancellationToken);

                if (healingResult.Success)
                {
                    _logger.LogInformation("Build healed successfully after {AttemptCount} attempts",
                        healingResult.HealingAttempts.Count);
                    result.FinalBuildResult = healingResult.FinalBuildResult;
                    result.HealingAttempts = healingResult.HealingAttempts;
                }
                else
                {
                    _logger.LogError("Could not heal build failures after {MaxRetries} attempts", MaxRetries);
                    result.Status = "failed";
                    result.HealingAttempts = healingResult.HealingAttempts;
                    stopwatch.Stop();
                    result.TotalDurationMs = stopwatch.ElapsedMilliseconds;
                    return result;
                }
            }

            // Phase 4: Test
            var projectPath = input.ProjectPath ?? ".";
            var testProjectPath = FindTestProject(projectPath);

            if (!string.IsNullOrEmpty(testProjectPath))
            {
                var testResult = await testAgent.RunTestsAsync(testProjectPath, cancellationToken: cancellationToken);
                result.FinalTestResult = testResult;

                if (!testResult.Success)
                {
                    _logger.LogWarning("Tests failed: {FailedCount} failed out of {TotalCount}",
                        testResult.FailedCount, testResult.TotalCount);

                    // Phase 5: Self-heal test failures
                    var testHealingResult = await HealTestFailuresAsync(
                        taskId, agent, buildAgent, testAgent, testResult, input, cancellationToken);

                    if (testHealingResult.Success)
                    {
                        _logger.LogInformation("Tests healed successfully after {AttemptCount} attempts",
                            testHealingResult.HealingAttempts.Count);
                        result.FinalTestResult = testHealingResult.FinalTestResult;
                        result.HealingAttempts.AddRange(testHealingResult.HealingAttempts);
                    }
                    else
                    {
                        _logger.LogError("Could not heal test failures");
                        result.Status = "failed";
                        result.HealingAttempts.AddRange(testHealingResult.HealingAttempts);
                        stopwatch.Stop();
                        result.TotalDurationMs = stopwatch.ElapsedMilliseconds;
                        return result;
                    }
                }
            }
            else
            {
                _logger.LogInformation("No test project found, skipping tests");
            }

            result.Status = "success";
            _logger.LogInformation("Task {TaskId} completed successfully", taskId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception in self-healing execution");
            result.Status = "error";
            
            // Record error to memory
            await RecordErrorToMemoryAsync(taskId, ex.Message, ex.StackTrace ?? "");
        }

        stopwatch.Stop();
        result.TotalDurationMs = stopwatch.ElapsedMilliseconds;

        return result;
    }

    private async Task<SelfHealingResult> HealBuildFailuresAsync(
        string taskId,
        IAgent agent,
        IBuildAgent buildAgent,
        BuildResult initialBuildResult,
        AgentTaskInput input,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Attempting to heal {ErrorCount} build errors", initialBuildResult.ErrorCount);

        var healingResult = new SelfHealingResult
        {
            FinalBuildResult = initialBuildResult
        };

        var analysis = _failureAnalyzer.AnalyzeBuildFailure(initialBuildResult);

        for (int attempt = 1; attempt <= MaxRetries; attempt++)
        {
            _logger.LogInformation("Build healing attempt {Attempt}/{MaxRetries}", attempt, MaxRetries);

            var healingAttempt = new SelfHealingAttempt
            {
                TaskId = taskId,
                AttemptNumber = attempt,
                FailureDescription = analysis.RootCause,
                FailureType = "build"
            };

            try
            {
                // Generate fix using MCP with adjusted parameters
                var fixPrompt = GenerateFixPrompt(analysis, initialBuildResult);

                // Record healing attempt to memory
                await RecordHealingAttemptToMemoryAsync(taskId, attempt, analysis);

                // For now, we'll simulate fix generation
                // In production, this would call the DebugAgent with MCP-selected model
                _logger.LogInformation("Generated fix prompt for {ErrorCount} errors", initialBuildResult.ErrorCount);

                // Try rebuild
                var rebuildResult = await buildAgent.BuildAsync(input.ProjectPath ?? ".", "Debug", cancellationToken);
                healingAttempt.BuildResultAfterFix = rebuildResult;

                if (rebuildResult.Success)
                {
                    _logger.LogInformation("Build succeeded after healing attempt {Attempt}", attempt);
                    healingAttempt.Succeeded = true;
                    healingResult.FinalBuildResult = rebuildResult;
                    healingResult.Success = true;
                    healingResult.HealingAttempts.Add(healingAttempt);
                    break;
                }
                else
                {
                    _logger.LogWarning("Rebuild still has {ErrorCount} errors", rebuildResult.ErrorCount);
                    // Continue to next attempt
                }

                healingResult.HealingAttempts.Add(healingAttempt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during healing attempt {Attempt}", attempt);
                healingAttempt.Succeeded = false;
                healingResult.HealingAttempts.Add(healingAttempt);
            }
        }

        return healingResult;
    }

    private async Task<SelfHealingResult> HealTestFailuresAsync(
        string taskId,
        IAgent agent,
        IBuildAgent buildAgent,
        ITestAgent testAgent,
        TestResult initialTestResult,
        AgentTaskInput input,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Attempting to heal {FailedCount} test failures", initialTestResult.FailedCount);

        var healingResult = new SelfHealingResult
        {
            FinalTestResult = initialTestResult
        };

        var analysis = _failureAnalyzer.AnalyzeTestFailure(initialTestResult);

        for (int attempt = 1; attempt <= MaxTestRetries; attempt++)
        {
            _logger.LogInformation("Test healing attempt {Attempt}/{MaxRetries}", attempt, MaxTestRetries);

            var healingAttempt = new SelfHealingAttempt
            {
                TaskId = taskId,
                AttemptNumber = attempt,
                FailureDescription = analysis.RootCause,
                FailureType = "test"
            };

            try
            {
                // Generate fix using MCP
                var fixPrompt = GenerateFixPrompt(analysis, initialTestResult);
                
                // Record healing attempt
                await RecordHealingAttemptToMemoryAsync(taskId, attempt, analysis);

                // Try rebuild and retest
                var rebuildResult = await buildAgent.BuildAsync(input.ProjectPath ?? ".", "Debug", cancellationToken);
                if (!rebuildResult.Success)
                {
                    _logger.LogWarning("Rebuild failed during test healing");
                    continue;
                }

                var testProjectPath = FindTestProject(input.ProjectPath ?? ".");
                if (string.IsNullOrEmpty(testProjectPath))
                    break;

                var retestResult = await testAgent.RunTestsAsync(testProjectPath, cancellationToken: cancellationToken);
                healingAttempt.TestResultAfterFix = retestResult;

                if (retestResult.Success)
                {
                    _logger.LogInformation("Tests succeeded after healing attempt {Attempt}", attempt);
                    healingAttempt.Succeeded = true;
                    healingResult.FinalTestResult = retestResult;
                    healingResult.Success = true;
                    healingResult.HealingAttempts.Add(healingAttempt);
                    break;
                }

                healingResult.HealingAttempts.Add(healingAttempt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during test healing attempt {Attempt}", attempt);
                healingAttempt.Succeeded = false;
                healingResult.HealingAttempts.Add(healingAttempt);
            }
        }

        return healingResult;
    }

    private string GenerateFixPrompt(FailureAnalysis analysis, BuildResult buildResult)
    {
        return $@"
Fix the following build errors:

Root Cause: {analysis.RootCause}
Severity: {analysis.Severity}
Affected Files: {string.Join(", ", analysis.AffectedFiles)}

Error Patterns: {string.Join(", ", analysis.ErrorPatterns.Select(p => $"{p.PatternName} ({p.Count})"))}

Suggested Approaches: {string.Join(", ", analysis.SuggestedApproaches)}

Errors:
{string.Join("\n", buildResult.Errors.Take(5).Select(e => $"- {e.Code}: {e.Message} in {e.FilePath}:{e.LineNumber}"))}

Generate a concise fix for these errors.
";
    }

    private string GenerateFixPrompt(FailureAnalysis analysis, TestResult testResult)
    {
        return $@"
Fix the following test failures:

Root Cause: {analysis.RootCause}
Severity: {analysis.Severity}
Failed Tests: {testResult.FailedCount}/{testResult.TotalCount}

Error Patterns: {string.Join(", ", analysis.ErrorPatterns.Select(p => $"{p.PatternName} ({p.Count})"))}

Suggested Approaches: {string.Join(", ", analysis.SuggestedApproaches)}

Failed Tests:
{string.Join("\n", testResult.FailedTests.Take(3).Select(t => $"- {t.TestName}: {t.FailureMessage}"))}

Generate fixes for these test failures.
";
    }

    private string FindTestProject(string projectPath)
    {
        // For now, return null - in production this would search for test projects
        return null;
    }

    private async Task RecordHealingAttemptToMemoryAsync(
        string taskId,
        int attemptNumber,
        FailureAnalysis analysis)
    {
        try
        {
            var memory = new DecisionMemory
            {
                Content = $"Self-healing attempt {attemptNumber}: {analysis.RootCause}",
                Reason = $"Attempting to fix compilation/test failures for task {taskId}",
                ReferenceId = taskId
            };

            await _memoryRepository.CreateAsync(memory);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record healing attempt to memory");
        }
    }

    private async Task RecordErrorToMemoryAsync(string taskId, string error, string stackTrace)
    {
        try
        {
            var memory = new FailureMemory
            {
                Content = $"Task execution error: {error}",
                Reason = "Unhandled exception in self-healing execution",
                ReferenceId = taskId,
                Resolution = "Review logs and check implementation"
            };

            await _memoryRepository.CreateAsync(memory);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record error to memory");
        }
    }
}

/// <summary>
/// Represents the result of a self-healing attempt.
/// </summary>
private class SelfHealingResult
{
    public bool Success { get; set; }
    public BuildResult? FinalBuildResult { get; set; }
    public TestResult? FinalTestResult { get; set; }
    public List<SelfHealingAttempt> HealingAttempts { get; set; } = new();
}
