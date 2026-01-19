namespace DevAgent.Memory;

/// <summary>
/// Service interface for memory operations (sole persistence layer).
/// </summary>
public interface IMemoryService
{
    // Agent State
    Task SaveAgentStateAsync(AgentState state);
    Task<AgentState?> GetAgentStateAsync(string taskId);

    // Memory Recording (append-only)
    Task RecordBusinessDomainMemoryAsync(string content, string reason);
    Task RecordApplicationFlowMemoryAsync(string content, string reason);
    Task RecordDecisionMemoryAsync(string content, string reason);
    Task RecordFailureMemoryAsync(string content, string reason, string? stackTrace = null);

    // Memory Retrieval
    Task<List<BusinessDomainMemory>> QueryBusinessDomainMemoryAsync(string query, int topK = 5);
    Task<List<ApplicationFlowMemory>> QueryApplicationFlowMemoryAsync(string query, int topK = 5);
    Task<List<DecisionMemory>> QueryDecisionMemoryAsync(string query, int topK = 5);
    Task<List<FailureMemory>> QueryFailureMemoryAsync(string query, int topK = 5);
}
