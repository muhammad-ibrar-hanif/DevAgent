namespace DevAgent.Orchestrator;

/// <summary>
/// Orchestrates agent coordination and workflow execution.
/// Only project allowed to coordinate multi-agent logic.
/// </summary>
public interface IOrchestrator
{
    Task ResumeTaskAsync(string taskId);
    Task ExecuteWorkflowAsync(string workflowId);
}
