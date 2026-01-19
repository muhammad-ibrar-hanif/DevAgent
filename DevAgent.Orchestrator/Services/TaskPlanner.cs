using System.Text.Json;
using Microsoft.SemanticKernel;
using Microsoft.Extensions.Logging;

namespace DevAgent.Orchestrator;

/// <summary>
/// Represents a planned task with agent assignment and ordering information.
/// Created by the Planner from a high-level requirement.
/// </summary>
public class PlannedTask
{
    /// <summary>Gets or sets the sequence order (1-based).</summary>
    public int Sequence { get; set; }

    /// <summary>Gets or sets the agent type to handle this task.</summary>
    public AgentType Agent { get; set; }

    /// <summary>Gets or sets the task description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets prerequisite descriptions that must be completed.</summary>
    public List<string> Prerequisites { get; set; } = new();

    /// <summary>Gets or sets the sequence numbers of tasks this depends on.</summary>
    public List<int> DependsOn { get; set; } = new();

    /// <summary>Gets or sets the estimated complexity (low, medium, high).</summary>
    public string Complexity { get; set; } = "medium";

    /// <summary>Gets or sets the estimated execution time in seconds.</summary>
    public int EstimatedDurationSeconds { get; set; }
}

/// <summary>
/// Service that decomposes high-level tasks into subtasks using Semantic Kernel Planner.
/// </summary>
public interface ITaskPlanner
{
    /// <summary>
    /// Plans a high-level task by decomposing it into subtasks for different agents.
    /// </summary>
    /// <param name="taskDescription">The high-level task description.</param>
    /// <param name="context">Optional context information.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of planned tasks in execution order.</returns>
    Task<List<PlannedTask>> PlanTaskAsync(string taskDescription, string? context = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a task plan for logical consistency and dependency ordering.
    /// </summary>
    /// <param name="plan">The task plan to validate.</param>
    /// <returns>List of validation errors (empty if valid).</returns>
    List<string> ValidatePlan(List<PlannedTask> plan);
}

/// <summary>
/// Implementation of task planner using Semantic Kernel.
/// </summary>
public class TaskPlanner : ITaskPlanner
{
    private readonly Kernel _kernel;
    private readonly ILogger<TaskPlanner> _logger;

    public TaskPlanner(Kernel kernel, ILogger<TaskPlanner> logger)
    {
        _kernel = kernel ?? throw new ArgumentNullException(nameof(kernel));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<List<PlannedTask>> PlanTaskAsync(
        string taskDescription,
        string? context = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Planning task: {Description}", taskDescription);

            // Call the DecomposeTask skill
            var skill = _kernel.GetFunction("AgentOrchestrationSkills", "DecomposeTask");
            if (skill == null)
            {
                throw new InvalidOperationException("DecomposeTask skill not found");
            }

            var result = await _kernel.InvokeAsync(skill,
                new KernelArguments
                {
                    ["taskDescription"] = taskDescription,
                    ["context"] = context ?? string.Empty
                });

            var resultText = result.GetValue<string>();
            if (string.IsNullOrEmpty(resultText))
            {
                throw new InvalidOperationException("Planner returned empty result");
            }

            // Parse the JSON result into PlannedTask objects
            var jsonDocument = JsonDocument.Parse(resultText);
            var plannedTasks = new List<PlannedTask>();

            if (jsonDocument.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var element in jsonDocument.RootElement.EnumerateArray())
                {
                    var task = ParsePlannedTask(element);
                    plannedTasks.Add(task);
                }
            }

            _logger.LogInformation("Planned task into {Count} subtasks", plannedTasks.Count);

            // Validate the plan
            var validationErrors = ValidatePlan(plannedTasks);
            if (validationErrors.Any())
            {
                _logger.LogWarning("Plan validation errors: {Errors}",
                    string.Join(", ", validationErrors));
            }

            return plannedTasks;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error planning task: {Description}", taskDescription);
            throw;
        }
    }

    public List<string> ValidatePlan(List<PlannedTask> plan)
    {
        var errors = new List<string>();

        if (plan.Count == 0)
        {
            errors.Add("Plan is empty");
            return errors;
        }

        // Check sequence is 1-based and contiguous
        var sequences = plan.Select(t => t.Sequence).OrderBy(s => s).ToList();
        for (int i = 0; i < sequences.Count; i++)
        {
            if (sequences[i] != i + 1)
            {
                errors.Add($"Sequence numbers are not contiguous. Expected {i + 1}, found {sequences[i]}");
            }
        }

        // Check dependencies are valid
        foreach (var task in plan)
        {
            foreach (var dependency in task.DependsOn)
            {
                if (!plan.Any(t => t.Sequence == dependency))
                {
                    errors.Add($"Task {task.Sequence} depends on non-existent task {dependency}");
                }

                if (dependency >= task.Sequence)
                {
                    errors.Add($"Task {task.Sequence} has invalid dependency on task {dependency} (must be earlier in sequence)");
                }
            }
        }

        // Check prerequisites are met
        foreach (var task in plan)
        {
            if (task.Prerequisites.Any() && task.DependsOn.Count == 0)
            {
                _logger.LogWarning("Task {Sequence} has prerequisites but no dependencies specified", task.Sequence);
            }
        }

        return errors;
    }

    private PlannedTask ParsePlannedTask(System.Text.Json.JsonElement element)
    {
        var task = new PlannedTask();

        if (element.TryGetProperty("sequence", out var seq))
            task.Sequence = seq.GetInt32();

        if (element.TryGetProperty("agent", out var agent))
        {
            var agentName = agent.GetString() ?? "Code";
            task.Agent = Enum.Parse<AgentType>(agentName, ignoreCase: true);
        }

        if (element.TryGetProperty("description", out var desc))
            task.Description = desc.GetString() ?? string.Empty;

        if (element.TryGetProperty("complexity", out var complexity))
            task.Complexity = complexity.GetString() ?? "medium";

        if (element.TryGetProperty("prerequisites", out var prereqs))
        {
            if (prereqs.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var prereq in prereqs.EnumerateArray())
                {
                    task.Prerequisites.Add(prereq.GetString() ?? string.Empty);
                }
            }
        }

        if (element.TryGetProperty("depends_on", out var deps))
        {
            if (deps.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var dep in deps.EnumerateArray())
                {
                    if (int.TryParse(dep.GetString() ?? "0", out var depSeq))
                    {
                        task.DependsOn.Add(depSeq);
                    }
                }
            }
        }

        return task;
    }
}

/// <summary>
/// Service that dispatches tasks to agents based on task type and availability.
/// Manages agent pools and ensures thread-safe task distribution.
/// </summary>
public interface ITaskDispatcher
{
    /// <summary>
    /// Dispatches a task to the appropriate agent.
    /// </summary>
    /// <param name="orchestratorService">The orchestrator service for persistence.</param>
    /// <param name="task">The task to dispatch.</param>
    /// <param name="agents">Available agent implementations (by AgentType).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The executed task with results or error information.</returns>
    Task<AgentTask> DispatchAsync(
        IOrchestratorService orchestratorService,
        AgentTask task,
        Dictionary<AgentType, IAgent> agents,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets statistics about dispatch operations.
    /// </summary>
    /// <returns>Dictionary of dispatch statistics.</returns>
    Dictionary<string, object> GetDispatchStatistics();
}

/// <summary>
/// Implementation of task dispatcher.
/// </summary>
public class TaskDispatcher : ITaskDispatcher
{
    private readonly ILogger<TaskDispatcher> _logger;
    private readonly IMcpIntegrationService _mcpService;
    private readonly object _syncLock = new();
    private long _totalDispatched = 0;
    private long _totalSuccessful = 0;
    private long _totalFailed = 0;

    public TaskDispatcher(ILogger<TaskDispatcher> logger, IMcpIntegrationService mcpService)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _mcpService = mcpService ?? throw new ArgumentNullException(nameof(mcpService));
    }

    public async Task<AgentTask> DispatchAsync(
        IOrchestratorService orchestratorService,
        AgentTask task,
        Dictionary<AgentType, IAgent> agents,
        CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            _totalDispatched++;
        }

        try
        {
            _logger.LogInformation("Dispatching task {TaskId} to agent {AgentType}",
                task.TaskId, task.AgentType);

            // Validate agent is available
            if (!agents.TryGetValue(task.AgentType, out var agent))
            {
                throw new InvalidOperationException($"No agent available for type {task.AgentType}");
            }

            // Update task status to Running
            var dispatchedTask = await orchestratorService.DispatchTaskAsync(task.TaskId, agent, cancellationToken);

            // Parse input
            var input = JsonSerializer.Deserialize<AgentTaskInput>(task.Input) ?? new AgentTaskInput();

            // Validate agent can handle this task
            if (!agent.CanHandle(input))
            {
                throw new InvalidOperationException($"Agent {agent.AgentName} cannot handle this task");
            }

            // Execute the task
            _logger.LogInformation("Executing task {TaskId} on agent {AgentName}",
                task.TaskId, agent.AgentName);

            var output = await agent.ExecuteAsync(task.TaskId, input, cancellationToken);

            // Update task with output
            task.Status = output.Success ? AgentTaskStatus.Completed : AgentTaskStatus.Failed;
            task.Output = JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true });
            task.CompletedAt = DateTime.UtcNow;

            if (!output.Success)
            {
                task.ErrorMessage = output.ErrorMessage ?? "Task failed";
                task.Status = AgentTaskStatus.Failed;
            }

            // Persist the result
            await orchestratorService.RecordActionAsync(
                task.TaskId,
                output.Success ? "Completed" : "Failed",
                task.Status,
                $"Agent {agent.AgentName} execution result",
                output.Result);

            lock (_syncLock)
            {
                if (output.Success)
                    _totalSuccessful++;
                else
                    _totalFailed++;
            }

            _logger.LogInformation("Task {TaskId} completed with status {Status}",
                task.TaskId, task.Status);

            return task;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Task {TaskId} was cancelled", task.TaskId);
            task.Status = AgentTaskStatus.Cancelled;
            task.CompletedAt = DateTime.UtcNow;
            task.ErrorMessage = "Task was cancelled";

            lock (_syncLock)
            {
                _totalFailed++;
            }

            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error dispatching task {TaskId}", task.TaskId);

            task.Status = AgentTaskStatus.Failed;
            task.CompletedAt = DateTime.UtcNow;
            task.ErrorMessage = ex.Message;
            task.ErrorStackTrace = ex.StackTrace;

            lock (_syncLock)
            {
                _totalFailed++;
            }

            throw;
        }
    }

    public Dictionary<string, object> GetDispatchStatistics()
    {
        lock (_syncLock)
        {
            return new Dictionary<string, object>
            {
                ["TotalDispatched"] = _totalDispatched,
                ["TotalSuccessful"] = _totalSuccessful,
                ["TotalFailed"] = _totalFailed,
                ["SuccessRate"] = _totalDispatched > 0
                    ? (double)_totalSuccessful / _totalDispatched
                    : 0.0
            };
        }
    }
}
