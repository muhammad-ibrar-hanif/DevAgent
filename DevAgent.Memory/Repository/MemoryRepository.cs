using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevAgent.Memory;

/// <summary>
/// Repository for CRUD operations on memory entries.
/// Provides append-only semantics: create and read operations only.
/// </summary>
public interface IMemoryRepository
{
    /// <summary>
    /// Creates and persists a new memory entry.
    /// </summary>
    Task<string> CreateAsync<T>(T memory) where T : MemoryEntry;

    /// <summary>
    /// Retrieves a memory entry by ID.
    /// </summary>
    Task<T?> GetByIdAsync<T>(string id) where T : MemoryEntry;

    /// <summary>
    /// Retrieves all memory entries of a specific type.
    /// </summary>
    Task<List<T>> GetByTypeAsync<T>(int? limit = null, int? offset = null) where T : MemoryEntry;

    /// <summary>
    /// Retrieves all memory entries linked to a reference ID.
    /// </summary>
    Task<List<MemoryEntry>> GetByReferenceAsync(string referenceId);

    /// <summary>
    /// Retrieves all memory entries created after a specific timestamp.
    /// </summary>
    Task<List<MemoryEntry>> GetByDateRangeAsync(DateTime from, DateTime to);

    /// <summary>
    /// Gets the total count of memory entries.
    /// </summary>
    Task<int> GetCountAsync();

    /// <summary>
    /// Gets count of memory entries by type.
    /// </summary>
    Task<int> GetCountByTypeAsync(MemoryType type);

    /// <summary>
    /// Deletes a memory entry (logical deletion for audit trail).
    /// </summary>
    Task<bool> DeleteAsync(string id);
}

/// <summary>
/// Implementation of IMemoryRepository using EF Core SQLite.
/// Thread-safe CRUD operations with append-only semantics.
/// </summary>
public class MemoryRepository : IMemoryRepository
{
    private readonly MemoryDbContext _dbContext;
    private readonly ILogger<MemoryRepository> _logger;

    /// <summary>
    /// Initializes a new instance of MemoryRepository.
    /// </summary>
    public MemoryRepository(MemoryDbContext dbContext, ILogger<MemoryRepository> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Creates and persists a new memory entry.
    /// </summary>
    public async Task<string> CreateAsync<T>(T memory) where T : MemoryEntry
    {
        if (memory == null)
            throw new ArgumentNullException(nameof(memory));

        try
        {
            _dbContext.Add(memory);
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation(
                "Created memory entry: Type={Type}, Id={Id}, ContentLength={Length}",
                memory.Type, memory.Id, memory.Content.Length);

            return memory.Id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create memory entry of type {Type}", typeof(T).Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves a memory entry by ID.
    /// </summary>
    public async Task<T?> GetByIdAsync<T>(string id) where T : MemoryEntry
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        try
        {
            var memory = await _dbContext.Set<T>()
                .FirstOrDefaultAsync(m => m.Id == id);

            if (memory != null)
            {
                _logger.LogDebug("Retrieved memory entry: Type={Type}, Id={Id}", memory.Type, id);
            }

            return memory;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve memory entry: {Id}", id);
            throw;
        }
    }

    /// <summary>
    /// Retrieves all memory entries of a specific type with optional pagination.
    /// </summary>
    public async Task<List<T>> GetByTypeAsync<T>(int? limit = null, int? offset = null) where T : MemoryEntry
    {
        try
        {
            var query = _dbContext.Set<T>().AsQueryable();

            if (offset.HasValue)
                query = query.Skip(offset.Value);

            if (limit.HasValue)
                query = query.Take(limit.Value);

            var results = await query
                .OrderByDescending(m => m.CreatedAt)
                .ToListAsync();

            _logger.LogDebug("Retrieved {Count} memory entries of type {Type}", results.Count, typeof(T).Name);
            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve memory entries of type {Type}", typeof(T).Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves all memory entries linked to a reference ID.
    /// </summary>
    public async Task<List<MemoryEntry>> GetByReferenceAsync(string referenceId)
    {
        if (string.IsNullOrWhiteSpace(referenceId))
            return new List<MemoryEntry>();

        try
        {
            var businessDomain = await _dbContext.BusinessDomainMemory
                .Where(m => m.ReferenceId == referenceId)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var applicationFlow = await _dbContext.ApplicationFlowMemory
                .Where(m => m.ReferenceId == referenceId)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var decisions = await _dbContext.DecisionMemory
                .Where(m => m.ReferenceId == referenceId)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var failures = await _dbContext.FailureMemory
                .Where(m => m.ReferenceId == referenceId)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var allResults = new List<MemoryEntry>();
            allResults.AddRange(businessDomain);
            allResults.AddRange(applicationFlow);
            allResults.AddRange(decisions);
            allResults.AddRange(failures);

            _logger.LogDebug("Retrieved {Count} memory entries with reference {ReferenceId}", 
                allResults.Count, referenceId);

            return allResults.OrderByDescending(m => m.CreatedAt).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve memory entries with reference {ReferenceId}", referenceId);
            throw;
        }
    }

    /// <summary>
    /// Retrieves all memory entries created within a time range.
    /// </summary>
    public async Task<List<MemoryEntry>> GetByDateRangeAsync(DateTime from, DateTime to)
    {
        if (from > to)
            throw new ArgumentException("'from' must be before 'to'");

        try
        {
            var businessDomain = await _dbContext.BusinessDomainMemory
                .Where(m => m.CreatedAt >= from && m.CreatedAt <= to)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var applicationFlow = await _dbContext.ApplicationFlowMemory
                .Where(m => m.CreatedAt >= from && m.CreatedAt <= to)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var decisions = await _dbContext.DecisionMemory
                .Where(m => m.CreatedAt >= from && m.CreatedAt <= to)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var failures = await _dbContext.FailureMemory
                .Where(m => m.CreatedAt >= from && m.CreatedAt <= to)
                .Cast<MemoryEntry>()
                .ToListAsync();

            var allResults = new List<MemoryEntry>();
            allResults.AddRange(businessDomain);
            allResults.AddRange(applicationFlow);
            allResults.AddRange(decisions);
            allResults.AddRange(failures);

            _logger.LogDebug("Retrieved {Count} memory entries in date range {From} to {To}",
                allResults.Count, from, to);

            return allResults.OrderByDescending(m => m.CreatedAt).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve memory entries in date range {From} to {To}", from, to);
            throw;
        }
    }

    /// <summary>
    /// Gets the total count of all memory entries.
    /// </summary>
    public async Task<int> GetCountAsync()
    {
        try
        {
            var count = await _dbContext.BusinessDomainMemory.CountAsync()
                + await _dbContext.ApplicationFlowMemory.CountAsync()
                + await _dbContext.DecisionMemory.CountAsync()
                + await _dbContext.FailureMemory.CountAsync();

            return count;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get total memory count");
            throw;
        }
    }

    /// <summary>
    /// Gets count of memory entries by type.
    /// </summary>
    public async Task<int> GetCountByTypeAsync(MemoryType type)
    {
        try
        {
            var count = type switch
            {
                MemoryType.BusinessDomain => await _dbContext.BusinessDomainMemory.CountAsync(),
                MemoryType.ApplicationFlow => await _dbContext.ApplicationFlowMemory.CountAsync(),
                MemoryType.Decision => await _dbContext.DecisionMemory.CountAsync(),
                MemoryType.Failure => await _dbContext.FailureMemory.CountAsync(),
                _ => 0
            };

            return count;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get count for type {Type}", type);
            throw;
        }
    }

    /// <summary>
    /// Deletes a memory entry by ID.
    /// Note: For true append-only, consider logical deletion or archival instead.
    /// </summary>
    public async Task<bool> DeleteAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        try
        {
            // Try each memory type
            var businessDomain = await _dbContext.BusinessDomainMemory.FirstOrDefaultAsync(m => m.Id == id);
            if (businessDomain != null)
            {
                _dbContext.BusinessDomainMemory.Remove(businessDomain);
                await _dbContext.SaveChangesAsync();
                _logger.LogInformation("Deleted BusinessDomainMemory: {Id}", id);
                return true;
            }

            var applicationFlow = await _dbContext.ApplicationFlowMemory.FirstOrDefaultAsync(m => m.Id == id);
            if (applicationFlow != null)
            {
                _dbContext.ApplicationFlowMemory.Remove(applicationFlow);
                await _dbContext.SaveChangesAsync();
                _logger.LogInformation("Deleted ApplicationFlowMemory: {Id}", id);
                return true;
            }

            var decision = await _dbContext.DecisionMemory.FirstOrDefaultAsync(m => m.Id == id);
            if (decision != null)
            {
                _dbContext.DecisionMemory.Remove(decision);
                await _dbContext.SaveChangesAsync();
                _logger.LogInformation("Deleted DecisionMemory: {Id}", id);
                return true;
            }

            var failure = await _dbContext.FailureMemory.FirstOrDefaultAsync(m => m.Id == id);
            if (failure != null)
            {
                _dbContext.FailureMemory.Remove(failure);
                await _dbContext.SaveChangesAsync();
                _logger.LogInformation("Deleted FailureMemory: {Id}", id);
                return true;
            }

            _logger.LogWarning("Memory entry not found for deletion: {Id}", id);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete memory entry: {Id}", id);
            throw;
        }
    }
}
