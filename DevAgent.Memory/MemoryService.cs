using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevAgent.Memory;

/// <summary>
/// Implements memory persistence with embedding-based retrieval.
/// Only project allowed to persist agent memory.
/// </summary>
public class MemoryService : IMemoryService
{
    private readonly MemoryDbContext _db;
    private readonly ILogger<MemoryService> _logger;

    public MemoryService(MemoryDbContext db, ILogger<MemoryService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task SaveAgentStateAsync(AgentState state)
    {
        var existing = await _db.AgentStates
            .FirstOrDefaultAsync(a => a.TaskId == state.TaskId);

        if (existing == null)
        {
            _db.AgentStates.Add(state);
        }
        else
        {
            existing.Status = state.Status;
            existing.Context = state.Context;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();
        _logger.LogInformation("Agent state saved for task {TaskId}", state.TaskId);
    }

    public async Task<AgentState?> GetAgentStateAsync(string taskId)
    {
        return await _db.AgentStates
            .FirstOrDefaultAsync(a => a.TaskId == taskId);
    }

    public async Task RecordBusinessDomainMemoryAsync(string content, string reason)
    {
        var memory = new BusinessDomainMemory
        {
            Content = content,
            Reason = reason
        };
        _db.BusinessDomainMemory.Add(memory);
        await _db.SaveChangesAsync();
        _logger.LogInformation("Recorded business domain memory: {Id}", memory.Id);
    }

    public async Task RecordApplicationFlowMemoryAsync(string content, string reason)
    {
        var memory = new ApplicationFlowMemory
        {
            Content = content,
            Reason = reason
        };
        _db.ApplicationFlowMemory.Add(memory);
        await _db.SaveChangesAsync();
        _logger.LogInformation("Recorded application flow memory: {Id}", memory.Id);
    }

    public async Task RecordDecisionMemoryAsync(string content, string reason)
    {
        var memory = new DecisionMemory
        {
            Content = content,
            Reason = reason
        };
        _db.DecisionMemory.Add(memory);
        await _db.SaveChangesAsync();
        _logger.LogInformation("Recorded decision memory: {Id}", memory.Id);
    }

    public async Task RecordFailureMemoryAsync(string content, string reason, string? stackTrace = null)
    {
        var memory = new FailureMemory
        {
            Content = content,
            Reason = reason,
            StackTrace = stackTrace
        };
        _db.FailureMemory.Add(memory);
        await _db.SaveChangesAsync();
        _logger.LogError("Recorded failure memory: {Id}", memory.Id);
    }

    public async Task<List<BusinessDomainMemory>> QueryBusinessDomainMemoryAsync(string query, int topK = 5)
    {
        // Placeholder: Will be implemented with vector embeddings in PHASE 2
        return await _db.BusinessDomainMemory
            .Where(m => m.Content.Contains(query))
            .Take(topK)
            .ToListAsync();
    }

    public async Task<List<ApplicationFlowMemory>> QueryApplicationFlowMemoryAsync(string query, int topK = 5)
    {
        return await _db.ApplicationFlowMemory
            .Where(m => m.Content.Contains(query))
            .Take(topK)
            .ToListAsync();
    }

    public async Task<List<DecisionMemory>> QueryDecisionMemoryAsync(string query, int topK = 5)
    {
        return await _db.DecisionMemory
            .Where(m => m.Content.Contains(query))
            .Take(topK)
            .ToListAsync();
    }

    public async Task<List<FailureMemory>> QueryFailureMemoryAsync(string query, int topK = 5)
    {
        return await _db.FailureMemory
            .Where(m => m.Content.Contains(query))
            .Take(topK)
            .ToListAsync();
    }
}
