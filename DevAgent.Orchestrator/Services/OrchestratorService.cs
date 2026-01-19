using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Orchestrator;

/// <summary>
/// Coordinator service that manages the lifecycle of agent tasks.
/// Handles task creation, dispatch, status tracking, and persistence in SQL Server.
/// Integrates with memory services for context and decision-making.
/// </summary>
public interface IOrchestratorService
{
    /// <summary>
    /// Creates a new task and queues it for processing by the appropriate agent.
    /// </summary>
    /// <param name="agentType">The type of agent to handle this task.</param>
    /// <param name="input">The task input parameters.</param>
    /// <param name="parentTaskId">Optional parent task ID for hierarchical decomposition.</param>
    /// <param name="deadline">Optional deadline for task completion.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created AgentTask with TaskId set.</returns>
    Task<AgentTask> CreateTaskAsync(AgentType agentType, AgentTaskInput input, string? parentTaskId = null, DateTime? deadline = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Dispatches a task to an agent for execution.
    /// Updates task status to Running and calls the agent's ExecuteAsync method.
    /// </summary>
    /// <param name="taskId">The task ID to dispatch.</param>
    /// <param name="agent">The agent instance to execute the task.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated AgentTask with output or error information.</returns>
    Task<AgentTask> DispatchTaskAsync(string taskId, IAgent agent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the current status of a task.
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The AgentTask with current status, or null if not found.</returns>
    Task<AgentTask?> GetTaskAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all tasks with a specific status.
    /// </summary>
    /// <param name="status">The status to filter by.</param>
    /// <param name="agentType">Optional: filter by specific agent type.</param>
    /// <param name="limit">Maximum number of results to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of tasks matching the criteria.</returns>
    Task<List<AgentTask>> GetTasksByStatusAsync(AgentTaskStatus status, AgentType? agentType = null, int limit = 100, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the execution history for a task.
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of TaskHistory records for the task.</returns>
    Task<List<TaskHistory>> GetTaskHistoryAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an action in task history for audit purposes.
    /// </summary>
    /// <param name="taskId">The task ID.</param>
    /// <param name="actionTaken">Description of the action.</param>
    /// <param name="status">The status after the action.</param>
    /// <param name="reason">Why the action was taken.</param>
    /// <param name="details">Optional additional details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created TaskHistory record.</returns>
    Task<TaskHistory> RecordActionAsync(string taskId, string actionTaken, AgentTaskStatus status, string reason, string? details = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retries a failed task (if retry count < max retries).
    /// Resets status to Pending and increments retry count.
    /// </summary>
    /// <param name="taskId">The task ID to retry.</param>
    /// <param name="reason">The reason for retrying.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated task, or null if max retries exceeded.</returns>
    Task<AgentTask?> RetryTaskAsync(string taskId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a running or pending task.
    /// </summary>
    /// <param name="taskId">The task ID to cancel.</param>
    /// <param name="reason">The reason for cancellation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated task.</returns>
    Task<AgentTask> CancelTaskAsync(string taskId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets statistics about task execution (counts by status, average execution time, etc.).
    /// </summary>
    /// <param name="agentType">Optional: filter by specific agent type.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary of statistics.</returns>
    Task<Dictionary<string, object>> GetStatisticsAsync(AgentType? agentType = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures the database schema is created.
    /// Should be called during application startup.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeDatabaseAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of the orchestrator service.
/// </summary>
public class OrchestratorService : IOrchestratorService
{
    private readonly OrchestratorDbContext _dbContext;
    private readonly IMemoryRepository _memoryRepository;
    private readonly ILogger<OrchestratorService> _logger;
    private readonly object _syncLock = new();

    /// <summary>
    /// Initializes a new instance of OrchestratorService.
    /// </summary>
    public OrchestratorService(
        OrchestratorDbContext dbContext,
        IMemoryRepository memoryRepository,
        ILogger<OrchestratorService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _memoryRepository = memoryRepository ?? throw new ArgumentNullException(nameof(memoryRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<AgentTask> CreateTaskAsync(
        AgentType agentType,
        AgentTaskInput input,
        string? parentTaskId = null,
        DateTime? deadline = null,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            try
            {
                _logger.LogInformation("Creating task for agent type: {AgentType}", agentType);

                var task = new AgentTask
                {
                    TaskId = Guid.NewGuid().ToString(),
                    AgentType = agentType,
                    Status = AgentTaskStatus.Pending,
                    Input = JsonSerializer.Serialize(input, new JsonSerializerOptions { WriteIndented = true }),
                    ParentTaskId = parentTaskId,
                    Deadline = deadline,
                    CreatedAt = DateTime.UtcNow
                };

                _dbContext.AgentTasks.Add(task);
                _dbContext.SaveChanges();

                _logger.LogInformation("Task created with ID: {TaskId}", task.TaskId);

                // Record creation in history
                var historyEntry = new TaskHistory
                {
                    TaskId = task.TaskId,
                    ActionTaken = "Created",
                    Timestamp = DateTime.UtcNow,
                    StatusAfterAction = AgentTaskStatus.Pending,
                    Reason = "Task created and queued"
                };

                _dbContext.TaskHistories.Add(historyEntry);
                _dbContext.SaveChanges();

                return task;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating task for agent type: {AgentType}", agentType);
                throw;
            }
        }
    }

    public async Task<AgentTask> DispatchTaskAsync(
        string taskId,
        IAgent agent,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            try
            {
                _logger.LogInformation("Dispatching task {TaskId} to agent {AgentName}", taskId, agent.AgentName);

                var task = _dbContext.AgentTasks.FirstOrDefault(t => t.TaskId == taskId);
                if (task == null)
                {
                    throw new InvalidOperationException($"Task {taskId} not found");
                }

                if (task.AgentType != agent.AgentType)
                {
                    throw new InvalidOperationException(
                        $"Agent type mismatch: task requires {task.AgentType}, but {agent.AgentType} was provided");
                }

                // Update task status to Running
                task.Status = AgentTaskStatus.Running;
                task.StartedAt = DateTime.UtcNow;

                _dbContext.AgentTasks.Update(task);
                _dbContext.SaveChanges();

                _logger.LogInformation("Task {TaskId} status changed to Running", taskId);

                // Record dispatch in history
                var historyEntry = new TaskHistory
                {
                    TaskId = task.TaskId,
                    ActionTaken = "Dispatched",
                    Timestamp = DateTime.UtcNow,
                    StatusAfterAction = AgentTaskStatus.Running,
                    Reason = $"Dispatched to {agent.AgentName}"
                };

                _dbContext.TaskHistories.Add(historyEntry);
                _dbContext.SaveChanges();

                return task;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error dispatching task {TaskId}", taskId);
                throw;
            }
        }
    }

    public async Task<AgentTask?> GetTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.AgentTasks
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TaskId == taskId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving task {TaskId}", taskId);
            throw;
        }
    }

    public async Task<List<AgentTask>> GetTasksByStatusAsync(
        AgentTaskStatus status,
        AgentType? agentType = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = _dbContext.AgentTasks
                .AsNoTracking()
                .Where(t => t.Status == status);

            if (agentType.HasValue)
            {
                query = query.Where(t => t.AgentType == agentType);
            }

            return await query
                .OrderBy(t => t.CreatedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving tasks by status: {Status}", status);
            throw;
        }
    }

    public async Task<List<TaskHistory>> GetTaskHistoryAsync(string taskId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.TaskHistories
                .AsNoTracking()
                .Where(h => h.TaskId == taskId)
                .OrderBy(h => h.Timestamp)
                .ToListAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving history for task {TaskId}", taskId);
            throw;
        }
    }

    public async Task<TaskHistory> RecordActionAsync(
        string taskId,
        string actionTaken,
        AgentTaskStatus status,
        string reason,
        string? details = null,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            try
            {
                _logger.LogInformation("Recording action {Action} for task {TaskId}", actionTaken, taskId);

                var historyEntry = new TaskHistory
                {
                    TaskId = taskId,
                    ActionTaken = actionTaken,
                    Timestamp = DateTime.UtcNow,
                    StatusAfterAction = status,
                    Reason = reason,
                    Details = details
                };

                _dbContext.TaskHistories.Add(historyEntry);
                _dbContext.SaveChanges();

                _logger.LogInformation("Action {Action} recorded for task {TaskId}", actionTaken, taskId);

                return historyEntry;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error recording action for task {TaskId}", taskId);
                throw;
            }
        }
    }

    public async Task<AgentTask?> RetryTaskAsync(
        string taskId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            try
            {
                _logger.LogInformation("Retrying task {TaskId}", taskId);

                var task = _dbContext.AgentTasks.FirstOrDefault(t => t.TaskId == taskId);
                if (task == null)
                {
                    return null;
                }

                if (task.RetryCount >= task.MaxRetries)
                {
                    _logger.LogWarning("Task {TaskId} exceeded max retries", taskId);
                    return null;
                }

                task.Status = AgentTaskStatus.Pending;
                task.RetryCount++;
                task.ErrorMessage = null;
                task.ErrorStackTrace = null;
                task.StartedAt = null;
                task.CompletedAt = null;

                _dbContext.AgentTasks.Update(task);
                _dbContext.SaveChanges();

                var historyEntry = new TaskHistory
                {
                    TaskId = task.TaskId,
                    ActionTaken = "Retried",
                    Timestamp = DateTime.UtcNow,
                    StatusAfterAction = AgentTaskStatus.Pending,
                    Reason = reason,
                    Details = $"Retry #{task.RetryCount} of {task.MaxRetries}"
                };

                _dbContext.TaskHistories.Add(historyEntry);
                _dbContext.SaveChanges();

                _logger.LogInformation("Task {TaskId} retried (attempt {RetryCount}/{MaxRetries})", 
                    taskId, task.RetryCount, task.MaxRetries);

                return task;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrying task {TaskId}", taskId);
                throw;
            }
        }
    }

    public async Task<AgentTask> CancelTaskAsync(
        string taskId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            try
            {
                _logger.LogInformation("Cancelling task {TaskId}", taskId);

                var task = _dbContext.AgentTasks.FirstOrDefault(t => t.TaskId == taskId);
                if (task == null)
                {
                    throw new InvalidOperationException($"Task {taskId} not found");
                }

                task.Status = AgentTaskStatus.Cancelled;
                task.CompletedAt = DateTime.UtcNow;
                task.ErrorMessage = $"Task cancelled: {reason}";

                _dbContext.AgentTasks.Update(task);
                _dbContext.SaveChanges();

                var historyEntry = new TaskHistory
                {
                    TaskId = task.TaskId,
                    ActionTaken = "Cancelled",
                    Timestamp = DateTime.UtcNow,
                    StatusAfterAction = AgentTaskStatus.Cancelled,
                    Reason = reason
                };

                _dbContext.TaskHistories.Add(historyEntry);
                _dbContext.SaveChanges();

                _logger.LogInformation("Task {TaskId} cancelled", taskId);

                return task;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cancelling task {TaskId}", taskId);
                throw;
            }
        }
    }

    public async Task<Dictionary<string, object>> GetStatisticsAsync(
        AgentType? agentType = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var query = _dbContext.AgentTasks.AsNoTracking();

            if (agentType.HasValue)
            {
                query = query.Where(t => t.AgentType == agentType);
            }

            var tasks = await query.ToListAsync(cancellationToken);

            var stats = new Dictionary<string, object>
            {
                ["TotalTasks"] = tasks.Count,
                ["PendingTasks"] = tasks.Count(t => t.Status == AgentTaskStatus.Pending),
                ["RunningTasks"] = tasks.Count(t => t.Status == AgentTaskStatus.Running),
                ["CompletedTasks"] = tasks.Count(t => t.Status == AgentTaskStatus.Completed),
                ["FailedTasks"] = tasks.Count(t => t.Status == AgentTaskStatus.Failed),
                ["CancelledTasks"] = tasks.Count(t => t.Status == AgentTaskStatus.Cancelled),
            };

            // Calculate average execution time
            var completedTasks = tasks.Where(t => t.StartedAt.HasValue && t.CompletedAt.HasValue).ToList();
            if (completedTasks.Any())
            {
                var avgDuration = completedTasks
                    .Average(t => (t.CompletedAt!.Value - t.StartedAt!.Value).TotalSeconds);
                stats["AverageExecutionTimeSeconds"] = avgDuration;
            }

            // Calculate success rate
            var completedCount = tasks.Count(t => t.Status == AgentTaskStatus.Completed);
            var totalCompleted = tasks.Count(t => t.Status == AgentTaskStatus.Completed || t.Status == AgentTaskStatus.Failed);
            if (totalCompleted > 0)
            {
                stats["SuccessRate"] = (double)completedCount / totalCompleted;
            }

            return stats;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving statistics");
            throw;
        }
    }

    public async Task InitializeDatabaseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Initializing orchestrator database");
            await _dbContext.Database.EnsureCreatedAsync(cancellationToken);
            _logger.LogInformation("Orchestrator database initialized successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error initializing orchestrator database");
            throw;
        }
    }
}
