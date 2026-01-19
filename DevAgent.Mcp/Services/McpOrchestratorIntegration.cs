using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Mcp;

/// <summary>
/// Helper service that integrates MCP into the orchestrator workflow.
/// Handles model/tool selection before agent execution and failure recovery.
/// </summary>
public interface IMcpOrchestratorIntegration
{
    /// <summary>
    /// Prepares a task for execution by selecting optimal model and tools.
    /// </summary>
    /// <param name="taskId">The orchestrator task ID.</param>
    /// <param name="agentType">The agent type performing the task.</param>
    /// <param name="taskDescription">The task description.</param>
    /// <param name="complexity">Estimated task complexity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete MCP selection with model and tools.</returns>
    Task<McpSelectionResult> PrepareTaskExecutionAsync(
        string taskId,
        string agentType,
        string taskDescription,
        string complexity = "medium",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Handles task failure by trying alternative model/tool selections.
    /// </summary>
    /// <param name="taskId">The failed task ID.</param>
    /// <param name="agentType">The agent type.</param>
    /// <param name="errorMessage">The error that occurred.</param>
    /// <param name="priorSelection">The prior selection that failed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Alternative MCP selection for retry, or null if no alternatives.</returns>
    Task<McpSelectionResult?> HandleTaskFailureAsync(
        string taskId,
        string agentType,
        string errorMessage,
        McpSelectionResult priorSelection,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an MCP decision to memory for learning and audit purposes.
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="selection">The MCP selection that was made.</param>
    /// <param name="success">Whether the selection led to successful execution.</param>
    /// <param name="executionTime">Time taken for execution in milliseconds.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RecordDecisionAsync(
        string taskId,
        McpSelectionResult selection,
        bool success,
        long executionTime,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of MCP-Orchestrator integration.
/// </summary>
public class McpOrchestratorIntegration : IMcpOrchestratorIntegration
{
    private readonly IMcpService _mcpService;
    private readonly IMemoryRepository _memoryRepository;
    private readonly ILogger<McpOrchestratorIntegration> _logger;

    public McpOrchestratorIntegration(
        IMcpService mcpService,
        IMemoryRepository memoryRepository,
        ILogger<McpOrchestratorIntegration> logger)
    {
        _mcpService = mcpService ?? throw new ArgumentNullException(nameof(mcpService));
        _memoryRepository = memoryRepository ?? throw new ArgumentNullException(nameof(memoryRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<McpSelectionResult> PrepareTaskExecutionAsync(
        string taskId,
        string agentType,
        string taskDescription,
        string complexity = "medium",
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Preparing task {TaskId} for execution (agent: {AgentType}, complexity: {Complexity})",
            taskId, agentType, complexity);

        var context = new TaskContext
        {
            TaskId = taskId,
            AgentType = agentType,
            TaskDescription = taskDescription,
            Complexity = complexity,
            RequiredCapabilities = GetRequiredCapabilities(agentType),
            PriorFailures = new()  // No prior failures on first attempt
        };

        try
        {
            var selection = await _mcpService.GetSelectionAsync(context, cancellationToken);

            if (!selection.IsValid)
            {
                _logger.LogWarning("MCP selection invalid for task {TaskId}: {Errors}",
                    taskId, string.Join("; ", selection.ValidationErrors));
                return selection;
            }

            _logger.LogInformation("Task {TaskId} prepared with model {ModelId} and {ToolCount} tools",
                taskId, selection.SelectedModel?.ModelId ?? "none", selection.SelectedTools.Count);

            return selection;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error preparing task {TaskId}", taskId);
            return new McpSelectionResult
            {
                IsValid = false,
                ValidationErrors = new List<string> { ex.Message }
            };
        }
    }

    public async Task<McpSelectionResult?> HandleTaskFailureAsync(
        string taskId,
        string agentType,
        string errorMessage,
        McpSelectionResult priorSelection,
        CancellationToken cancellationToken = default)
    {
        _logger.LogWarning("Handling task failure for {TaskId}: {Error}",
            taskId, errorMessage);

        // Create alternative context with prior failures
        var failedModelId = priorSelection.SelectedModel?.ModelId ?? "unknown";
        var context = new TaskContext
        {
            TaskId = taskId,
            AgentType = agentType,
            TaskDescription = $"Retry after failure: {errorMessage}",
            Complexity = "high",  // Treat retry as high complexity for more resources
            RequiredCapabilities = GetRequiredCapabilities(agentType),
            PriorFailures = new List<string> { failedModelId }  // Avoid prior selection
        };

        try
        {
            var alternativeSelection = await _mcpService.GetSelectionAsync(context, cancellationToken);

            if (!alternativeSelection.IsValid)
            {
                _logger.LogWarning("No alternative MCP selection available for retry");
                return null;
            }

            // Check if we actually got a different model
            if (alternativeSelection.SelectedModel?.ModelId == priorSelection.SelectedModel?.ModelId)
            {
                _logger.LogInformation("Alternative selection chose same model (no alternatives available)");
                return null;  // No point retrying with same model
            }

            _logger.LogInformation("Alternative selection for task {TaskId}: model {ModelId}",
                taskId, alternativeSelection.SelectedModel?.ModelId);

            return alternativeSelection;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling task failure for {TaskId}", taskId);
            return null;
        }
    }

    public async Task RecordDecisionAsync(
        string taskId,
        McpSelectionResult selection,
        bool success,
        long executionTime,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Recording MCP decision for task {TaskId} (success: {Success}, time: {Duration}ms)",
            taskId, success, executionTime);

        try
        {
            // Record model decision
            if (selection.SelectedModel != null)
            {
                var modelMemory = new DecisionMemory
                {
                    Content = $"Model {selection.SelectedModel.ModelId} selected for task {taskId}: {selection.ModelSelectionReason}",
                    Reason = $"Model selection for task (success: {success}, duration: {executionTime}ms)",
                    ReferenceId = taskId
                };

                await _memoryRepository.CreateAsync(modelMemory);
            }

            // Record tool decisions
            foreach (var tool in selection.SelectedTools)
            {
                var toolMemory = new DecisionMemory
                {
                    Content = $"Tool {tool.Name} selected for task {taskId}: {selection.ToolSelectionReasons.GetValueOrDefault(tool.ToolId, "no reason given")}",
                    Reason = $"Tool selection for task (success: {success})",
                    ReferenceId = taskId
                };

                await _memoryRepository.CreateAsync(toolMemory);
            }

            // Record overall execution outcome
            if (!success)
            {
                var failureMemory = new FailureMemory
                {
                    Content = $"MCP-selected execution failed for task {taskId}. Model: {selection.SelectedModel?.ModelId}, Tools: {string.Join(", ", selection.SelectedTools.Select(t => t.Name))}",
                    Reason = "Task execution failed despite MCP selection",
                    ReferenceId = taskId,
                    Resolution = "Retry with alternative MCP selection recommended"
                };

                await _memoryRepository.CreateAsync(failureMemory);
            }

            _logger.LogInformation("MCP decision recorded for task {TaskId}", taskId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error recording MCP decision for task {TaskId}", taskId);
            // Don't fail the entire operation if memory recording fails
        }
    }

    private List<string> GetRequiredCapabilities(string agentType)
    {
        return agentType.ToLower() switch
        {
            "code" or "codegen" => new List<string> { "code-generation", "tool-use", "long-context" },
            "test" => new List<string> { "code-understanding", "tool-use" },
            "debug" => new List<string> { "reasoning", "analysis", "tool-use" },
            "review" => new List<string> { "analysis", "tool-use" },
            "requirement" => new List<string> { "reasoning", "language-understanding" },
            "domain" => new List<string> { "reasoning", "domain-modeling" },
            "devops" => new List<string> { "tool-use", "shell-execution" },
            _ => new List<string> { "general" }
        };
    }
}
