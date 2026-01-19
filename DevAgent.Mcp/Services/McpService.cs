using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Mcp;

/// <summary>
/// Main MCP service interface for model and tool selection.
/// Orchestrates decisions across the MCP system.
/// </summary>
public interface IMcpService
{
    /// <summary>
    /// Selects an optimal model for the given task context.
    /// </summary>
    /// <param name="context">Task context containing agent type, complexity, etc.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Model selection decision with reasoning.</returns>
    Task<ModelDecision> SelectModelAsync(TaskContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Selects tools appropriate for the task.
    /// </summary>
    /// <param name="context">Task context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of tool decisions with reasoning.</returns>
    Task<List<ToolDecision>> SelectToolsAsync(TaskContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invokes a specific tool with the given input.
    /// </summary>
    /// <param name="toolRequest">Tool invocation request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tool invocation result.</returns>
    Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest toolRequest, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the complete MCP selection result (model + tools) for a task.
    /// </summary>
    /// <param name="context">Task context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete selection result.</returns>
    Task<McpSelectionResult> GetSelectionAsync(TaskContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all available models.
    /// </summary>
    /// <returns>List of models.</returns>
    List<ModelInfo> GetAvailableModels();

    /// <summary>
    /// Gets all available tools.
    /// </summary>
    /// <returns>List of tools.</returns>
    List<ToolInfo> GetAvailableTools();

    /// <summary>
    /// Gets tools for a specific category.
    /// </summary>
    /// <param name="category">Tool category.</param>
    /// <returns>List of tools in category.</returns>
    List<ToolInfo> GetToolsByCategory(string category);

    /// <summary>
    /// Checks health/status of MCP system.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Health status information.</returns>
    Task<Dictionary<string, object>> GetHealthAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of MCP service.
/// Coordinates model and tool selection, handles tool invocation, and manages decisions.
/// </summary>
public class McpService : IMcpService
{
    private readonly IModelRegistry _modelRegistry;
    private readonly IToolRegistry _toolRegistry;
    private readonly ModelSelectionEngine _modelSelectionEngine;
    private readonly IMemoryRepository? _memoryRepository;
    private readonly ILogger<McpService> _logger;
    private readonly object _syncLock = new();

    /// <summary>
    /// Initializes a new instance of McpService.
    /// </summary>
    public McpService(
        IModelRegistry modelRegistry,
        IToolRegistry toolRegistry,
        ILogger<McpService> logger,
        IMemoryRepository? memoryRepository = null)
    {
        _modelRegistry = modelRegistry ?? throw new ArgumentNullException(nameof(modelRegistry));
        _toolRegistry = toolRegistry ?? throw new ArgumentNullException(nameof(toolRegistry));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _memoryRepository = memoryRepository;

        _modelSelectionEngine = new ModelSelectionEngine(_modelRegistry, logger);
    }

    public async Task<ModelDecision> SelectModelAsync(TaskContext context, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Selecting model for task {TaskId}, agent {AgentType}",
            context.TaskId, context.AgentType);

        // Get memory context if memory service is available
        if (_memoryRepository != null && !string.IsNullOrEmpty(context.MemoryContext))
        {
            _logger.LogInformation("Using memory context for model selection");
        }

        var decision = _modelSelectionEngine.SelectModelWithReasoning(context);

        // Optionally record decision in memory
        if (_memoryRepository != null)
        {
            try
            {
                var decisionMemory = new DecisionMemory
                {
                    Content = $"Model {decision.ModelSelected} selected for {context.AgentType}: {decision.Reason}",
                    Reason = $"Task {context.TaskId} model selection decision",
                    ReferenceId = context.TaskId
                };

                await _memoryRepository.CreateAsync(decisionMemory);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to record model decision in memory");
                // Don't fail the entire operation if memory recording fails
            }
        }

        return decision;
    }

    public async Task<List<ToolDecision>> SelectToolsAsync(TaskContext context, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Selecting tools for task {TaskId}, agent {AgentType}",
            context.TaskId, context.AgentType);

        var selectedTools = _toolRegistry.SelectTools(context);
        var toolDecisions = new List<ToolDecision>();

        foreach (var tool in selectedTools)
        {
            var decision = new ToolDecision
            {
                TaskId = context.TaskId,
                ToolId = tool.ToolId,
                ToolName = tool.Name,
                Reason = GenerateToolSelectionReason(tool, context),
                Timestamp = DateTime.UtcNow,
                WasInvoked = false
            };

            toolDecisions.Add(decision);

            _logger.LogInformation("Selected tool {ToolName} for {AgentType}: {Reason}",
                tool.Name, context.AgentType, decision.Reason);
        }

        return toolDecisions;
    }

    public async Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest toolRequest, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Invoking tool {ToolId}", toolRequest.ToolId);

        try
        {
            var result = await _toolRegistry.InvokeToolAsync(toolRequest, cancellationToken);

            if (result.Success)
            {
                _logger.LogInformation("Tool {ToolId} succeeded in {Duration}ms",
                    toolRequest.ToolId, result.ExecutionTimeMs);
            }
            else
            {
                _logger.LogWarning("Tool {ToolId} failed: {Error}",
                    toolRequest.ToolId, result.ErrorMessage);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Tool {ToolId} invocation was cancelled", toolRequest.ToolId);
            return new ToolInvocationResult
            {
                Success = false,
                ErrorMessage = "Tool invocation was cancelled"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invoking tool {ToolId}", toolRequest.ToolId);
            return new ToolInvocationResult
            {
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public async Task<McpSelectionResult> GetSelectionAsync(TaskContext context, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Getting complete MCP selection for task {TaskId}", context.TaskId);

        var result = new McpSelectionResult();

        try
        {
            // Select model
            var modelDecision = await SelectModelAsync(context, cancellationToken);
            result.SelectedModel = _modelRegistry.GetAllModels()
                .FirstOrDefault(m => m.ModelId == modelDecision.ModelSelected);
            result.ModelSelectionReason = modelDecision.Reason;

            // Select tools
            var toolDecisions = await SelectToolsAsync(context, cancellationToken);
            result.SelectedTools = toolDecisions.Select(td =>
                _toolRegistry.GetAllTools().FirstOrDefault(t => t.ToolId == td.ToolId))
                .Where(t => t != null)
                .Cast<ToolInfo>()
                .ToList();

            foreach (var toolDecision in toolDecisions)
            {
                result.ToolSelectionReasons[toolDecision.ToolId] = toolDecision.Reason;
            }

            result.IsValid = result.SelectedModel != null || result.SelectedTools.Count > 0;

            if (!result.IsValid)
            {
                result.ValidationErrors.Add("No valid model or tools could be selected");
            }

            _logger.LogInformation("MCP selection complete: {ModelId}, {ToolCount} tools",
                result.SelectedModel?.ModelId ?? "none", result.SelectedTools.Count);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting MCP selection");
            result.IsValid = false;
            result.ValidationErrors.Add(ex.Message);
            return result;
        }
    }

    public List<ModelInfo> GetAvailableModels() => _modelRegistry.GetAllModels();

    public List<ToolInfo> GetAvailableTools() => _toolRegistry.GetAllTools();

    public List<ToolInfo> GetToolsByCategory(string category) => _toolRegistry.GetToolsByCategory(category);

    public async Task<Dictionary<string, object>> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var models = _modelRegistry.GetAllModels();
            var tools = _toolRegistry.GetAllTools();

            var health = new Dictionary<string, object>
            {
                ["status"] = "healthy",
                ["availableModels"] = models.Count,
                ["availableTools"] = tools.Count,
                ["activeModels"] = models.Count(m => m.IsAvailable),
                ["activeTools"] = tools.Count(t => t.IsAvailable),
                ["timestamp"] = DateTime.UtcNow
            };

            return health;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking MCP health");
            return new Dictionary<string, object>
            {
                ["status"] = "unhealthy",
                ["error"] = ex.Message,
                ["timestamp"] = DateTime.UtcNow
            };
        }
    }

    private string GenerateToolSelectionReason(ToolInfo tool, TaskContext context)
    {
        var reasons = new List<string>();

        // Match tool category to agent type
        var agentType = context.AgentType.ToLower();
        if (agentType == "code" || agentType == "codegen")
        {
            if (tool.Category == "build") reasons.Add("required for building code");
            if (tool.Category == "analysis") reasons.Add("for code quality verification");
        }
        else if (agentType == "test")
        {
            if (tool.Category == "test") reasons.Add("needed for running tests");
            if (tool.Category == "build") reasons.Add("required to build before testing");
        }
        else if (agentType == "debug")
        {
            if (tool.Category == "analysis") reasons.Add("for diagnostic analysis");
        }
        else if (agentType == "review")
        {
            if (tool.Category == "analysis") reasons.Add("for code review analysis");
        }

        // All agents can use memory
        if (tool.Category == "memory")
        {
            reasons.Add("for context retrieval from DevAgent memory");
        }

        return string.Join("; ", reasons.Any() ? reasons : new List<string> { "general utility" });
    }
}
