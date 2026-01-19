using DevAgent.Memory;
using DevAgent.Mcp;
using Microsoft.Extensions.Logging;

namespace DevAgent.Orchestrator;

/// <summary>
/// Central orchestrator for multi-agent workflows.
/// Coordinates between Memory (persistence), Mcp (model/tool selection), and agents.
/// </summary>
public class Orchestrator : IOrchestrator
{
    private readonly IMemoryService _memory;
    private readonly IMcpService _mcp;
    private readonly ILogger<Orchestrator> _logger;

    public Orchestrator(
        IMemoryService memory,
        IMcpService mcp,
        ILogger<Orchestrator> logger)
    {
        _memory = memory;
        _mcp = mcp;
        _logger = logger;
    }

    public async Task ResumeTaskAsync(string taskId)
    {
        _logger.LogInformation("Resuming task: {TaskId}", taskId);
        
        // Retrieve persisted agent state from Memory
        var state = await _memory.GetAgentStateAsync(taskId);
        if (state == null)
        {
            _logger.LogWarning("Task {TaskId} not found in memory", taskId);
            return;
        }

        // Use Mcp to select appropriate model/tools
        var selectedModel = _mcp.SelectChatModel();
        
        _logger.LogInformation("Task {TaskId} resumed with model {Model}", taskId, selectedModel);
        // Continue workflow execution
    }

    public async Task ExecuteWorkflowAsync(string workflowId)
    {
        _logger.LogInformation("Executing workflow: {WorkflowId}", workflowId);
        // Orchestrate workflow across agents
        await Task.CompletedTask;
    }
}
