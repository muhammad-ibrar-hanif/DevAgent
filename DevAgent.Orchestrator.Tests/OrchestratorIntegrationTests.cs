using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using DevAgent.Memory;

namespace DevAgent.Orchestrator.Tests;

/// <summary>
/// Integration tests for the orchestrator system with SQL Server persistence.
/// Tests end-to-end workflows including task creation, planning, dispatching, and completion.
/// </summary>
public class OrchestratorIntegrationTests : IAsyncLifetime
{
    private OrchestratorDbContext _dbContext;
    private IOrchestratorService _orchestratorService;
    private ITaskDispatcher _taskDispatcher;
    private Mock<IMemoryRepository> _mockMemoryRepository;
    private Mock<ILogger<OrchestratorService>> _loggerService;
    private Mock<ILogger<TaskDispatcher>> _loggerDispatcher;
    private Mock<IMcpIntegrationService> _mockMcpService;

    public async Task InitializeAsync()
    {
        // Setup SQL Server test database
        var testDbName = $"DevAgentOrchestrator_Integration_{Guid.NewGuid():N}";
        var testConnectionString = $@"Server=.\SQLEXPRESS;Database={testDbName};Trusted_Connection=True;TrustServerCertificate=True;";

        var options = new DbContextOptionsBuilder<OrchestratorDbContext>()
            .UseSqlServer(testConnectionString)
            .Options;

        _dbContext = new OrchestratorDbContext(options);
        await _dbContext.Database.EnsureCreatedAsync();

        // Setup mocks and services
        _mockMemoryRepository = new Mock<IMemoryRepository>();
        _loggerService = new Mock<ILogger<OrchestratorService>>();
        _loggerDispatcher = new Mock<ILogger<TaskDispatcher>>();
        _mockMcpService = new Mock<IMcpIntegrationService>();

        _orchestratorService = new OrchestratorService(_dbContext, _mockMemoryRepository.Object, _loggerService.Object);
        _taskDispatcher = new TaskDispatcher(_loggerDispatcher.Object, _mockMcpService.Object);
    }

    public async Task DisposeAsync()
    {
        if (_dbContext != null)
        {
            await _dbContext.Database.EnsureDeletedAsync();
            await _dbContext.DisposeAsync();
        }
    }

    [Fact]
    public async Task EndToEndWorkflow_CompleteTaskWithHistory()
    {
        // Arrange
        var input = new AgentTaskInput
        {
            Description = "Implement user service",
            Parameters = new Dictionary<string, object> { ["framework"] = ".NET 8" }
        };

        // Act 1: Create task
        var createdTask = await _orchestratorService.CreateTaskAsync(
            AgentType.Code, input, deadline: DateTime.UtcNow.AddHours(2));

        Assert.NotEmpty(createdTask.TaskId);
        Assert.Equal(AgentTaskStatus.Pending, createdTask.Status);

        // Act 2: Retrieve task
        var retrievedTask = await _orchestratorService.GetTaskAsync(createdTask.TaskId);

        Assert.NotNull(retrievedTask);
        Assert.Equal(createdTask.TaskId, retrievedTask.TaskId);

        // Act 3: Simulate dispatch and execution
        var mockAgent = new Mock<IAgent>();
        mockAgent.Setup(a => a.AgentType).Returns(AgentType.Code);
        mockAgent.Setup(a => a.AgentName).Returns("CodeGenerationAgent");

        var dispatchedTask = await _orchestratorService.DispatchTaskAsync(createdTask.TaskId, mockAgent.Object);
        Assert.Equal(AgentTaskStatus.Running, dispatchedTask.Status);

        // Act 4: Record execution progress
        await _orchestratorService.RecordActionAsync(
            createdTask.TaskId,
            "GeneratingCode",
            AgentTaskStatus.Running,
            "Agent is generating implementation code",
            "Processing entities and services");

        // Act 5: Complete task
        var completionInput = new AgentTaskInput { Description = "Record completion" };
        var completionOutput = new AgentTaskOutput
        {
            Success = true,
            Result = "Generated UserService.cs with 500 lines of code",
            Metadata = new Dictionary<string, object> { ["linesOfCode"] = 500 }
        };

        var completedTask = await _orchestratorService.GetTaskAsync(createdTask.TaskId);
        completedTask.Status = AgentTaskStatus.Completed;
        completedTask.Output = System.Text.Json.JsonSerializer.Serialize(completionOutput);
        completedTask.CompletedAt = DateTime.UtcNow;
        _dbContext.AgentTasks.Update(completedTask);
        await _dbContext.SaveChangesAsync();

        await _orchestratorService.RecordActionAsync(
            createdTask.TaskId,
            "Completed",
            AgentTaskStatus.Completed,
            "Task completed successfully",
            "UserService.cs generated with full implementation");

        // Act 6: Verify history
        var history = await _orchestratorService.GetTaskHistoryAsync(createdTask.TaskId);

        // Assert
        Assert.NotEmpty(history);
        Assert.Contains(history, h => h.ActionTaken == "Created");
        Assert.Contains(history, h => h.ActionTaken == "Dispatched");
        Assert.Contains(history, h => h.ActionTaken == "GeneratingCode");
        Assert.Contains(history, h => h.ActionTaken == "Completed");

        var finalTask = await _orchestratorService.GetTaskAsync(createdTask.TaskId);
        Assert.Equal(AgentTaskStatus.Completed, finalTask.Status);
    }

    [Fact]
    public async Task MultipleAgentCoordination_ExecutesSequentialTasks()
    {
        // Arrange - Create sequential tasks for different agents
        var requirementInput = new AgentTaskInput { Description = "Analyze requirements" };
        var domainInput = new AgentTaskInput { Description = "Model domain" };
        var codeInput = new AgentTaskInput { Description = "Generate code" };

        // Act 1: Create requirement task
        var reqTask = await _orchestratorService.CreateTaskAsync(AgentType.Requirement, requirementInput);

        // Act 2: Create domain task with dependency
        var domainTask = await _orchestratorService.CreateTaskAsync(AgentType.Domain, domainInput, parentTaskId: reqTask.TaskId);

        // Act 3: Create code task with dependency
        var codeTask = await _orchestratorService.CreateTaskAsync(AgentType.Code, codeInput, parentTaskId: domainTask.TaskId);

        // Act 4: Get parent-child relationships
        var reqChildren = await _orchestratorService.GetTasksByStatusAsync(
            AgentTaskStatus.Pending, agentType: AgentType.Domain, limit: 10);

        var codeChildren = await _orchestratorService.GetTasksByStatusAsync(
            AgentTaskStatus.Pending, agentType: AgentType.Code, limit: 10);

        // Assert task hierarchy
        Assert.NotNull(domainTask.ParentTaskId);
        Assert.Equal(reqTask.TaskId, domainTask.ParentTaskId);
        Assert.NotNull(codeTask.ParentTaskId);
        Assert.Equal(domainTask.TaskId, codeTask.ParentTaskId);
    }

    [Fact]
    public async Task FailureAndRetry_TaskRetryWithMaxAttemptsLimit()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Task that will fail" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        // Act 1: Simulate first failure
        task.Status = AgentTaskStatus.Failed;
        task.ErrorMessage = "Network timeout";
        _dbContext.AgentTasks.Update(task);
        await _dbContext.SaveChangesAsync();

        await _orchestratorService.RecordActionAsync(task.TaskId, "Failed", AgentTaskStatus.Failed, "Network error occurred");

        // Act 2: Retry task
        var retriedTask1 = await _orchestratorService.RetryTaskAsync(task.TaskId, "Retrying after network timeout");

        Assert.NotNull(retriedTask1);
        Assert.Equal(AgentTaskStatus.Pending, retriedTask1.Status);
        Assert.Equal(1, retriedTask1.RetryCount);

        // Act 3: Simulate second failure
        retriedTask1.Status = AgentTaskStatus.Failed;
        retriedTask1.ErrorMessage = "Timeout again";
        _dbContext.AgentTasks.Update(retriedTask1);
        await _dbContext.SaveChangesAsync();

        // Act 4: Retry again
        var retriedTask2 = await _orchestratorService.RetryTaskAsync(task.TaskId, "Second retry attempt");

        Assert.NotNull(retriedTask2);
        Assert.Equal(2, retriedTask2.RetryCount);

        // Act 5: Exceed max retries
        retriedTask2.Status = AgentTaskStatus.Failed;
        retriedTask2.RetryCount = 3; // Equals MaxRetries
        _dbContext.AgentTasks.Update(retriedTask2);
        await _dbContext.SaveChangesAsync();

        var exceededRetry = await _orchestratorService.RetryTaskAsync(task.TaskId, "Should fail - max retries exceeded");

        // Assert
        Assert.Null(exceededRetry);
    }

    [Fact]
    public async Task TaskDeadline_TrackingTaskWithDeadline()
    {
        // Arrange
        var deadline = DateTime.UtcNow.AddHours(1);
        var input = new AgentTaskInput { Description = "Time-sensitive task" };

        // Act
        var task = await _orchestratorService.CreateTaskAsync(
            AgentType.Test, input, deadline: deadline);

        var retrievedTask = await _orchestratorService.GetTaskAsync(task.TaskId);

        // Assert
        Assert.NotNull(retrievedTask.Deadline);
        Assert.Equal(deadline.Date, retrievedTask.Deadline.Value.Date);
    }

    [Fact]
    public async Task ConcurrentTaskCreation_HandlesMultipleSimultaneousTasks()
    {
        // Arrange
        var taskCount = 10;
        var tasks = new List<Task<AgentTask>>();

        // Act - Create multiple tasks concurrently
        for (int i = 0; i < taskCount; i++)
        {
            var input = new AgentTaskInput { Description = $"Task {i}" };
            var agentType = (AgentType)(i % 7); // Cycle through agent types
            tasks.Add(_orchestratorService.CreateTaskAsync(agentType, input));
        }

        var createdTasks = await Task.WhenAll(tasks);

        // Assert
        Assert.Equal(taskCount, createdTasks.Length);
        Assert.All(createdTasks, t => Assert.NotEmpty(t.TaskId));

        // Verify all tasks were persisted
        var allTasks = await _orchestratorService.GetTasksByStatusAsync(
            AgentTaskStatus.Pending, limit: 100);
        Assert.Equal(taskCount, allTasks.Count);
    }

    [Fact]
    public async Task Persistence_TaskDataSurvivesDbReopen()
    {
        // Arrange
        var testDbName = $"DevAgentOrchestrator_Persist_{Guid.NewGuid():N}";
        var testConnectionString = $@"Server=.\SQLEXPRESS;Database={testDbName};Trusted_Connection=True;TrustServerCertificate=True;";

        var options1 = new DbContextOptionsBuilder<OrchestratorDbContext>()
            .UseSqlServer(testConnectionString)
            .Options;

        OrchestratorDbContext context1 = null;
        OrchestratorDbContext context2 = null;

        try
        {
            // Create database and add task
            context1 = new OrchestratorDbContext(options1);
            await context1.Database.EnsureCreatedAsync();

            var service1 = new OrchestratorService(
                context1,
                new Mock<IMemoryRepository>().Object,
                new Mock<ILogger<OrchestratorService>>().Object);

            var input = new AgentTaskInput { Description = "Persistence test" };
            var task = await service1.CreateTaskAsync(AgentType.Code, input);
            var createdId = task.TaskId;

            await context1.DisposeAsync();

            // Reopen database and verify task exists
            var options2 = new DbContextOptionsBuilder<OrchestratorDbContext>()
                .UseSqlServer(testConnectionString)
                .Options;

            context2 = new OrchestratorDbContext(options2);

            var service2 = new OrchestratorService(
                context2,
                new Mock<IMemoryRepository>().Object,
                new Mock<ILogger<OrchestratorService>>().Object);

            var retrievedTask = await service2.GetTaskAsync(createdId);

            // Assert
            Assert.NotNull(retrievedTask);
            Assert.Equal(createdId, retrievedTask.TaskId);
            Assert.Equal(AgentTaskStatus.Pending, retrievedTask.Status);
        }
        finally
        {
            if (context1 != null)
                await context1.Database.EnsureDeletedAsync();

            if (context2 != null)
                await context2.Database.EnsureDeletedAsync();

            await (context1?.DisposeAsync() ?? ValueTask.CompletedTask);
            await (context2?.DisposeAsync() ?? ValueTask.CompletedTask);
        }
    }

    [Fact]
    public async Task Statistics_AggregatesTaskMetrics()
    {
        // Arrange
        var codeInput = new AgentTaskInput { Description = "Code task" };
        var testInput = new AgentTaskInput { Description = "Test task" };
        var codeTask1 = await _orchestratorService.CreateTaskAsync(AgentType.Code, codeInput);
        var codeTask2 = await _orchestratorService.CreateTaskAsync(AgentType.Code, codeInput);
        var testTask = await _orchestratorService.CreateTaskAsync(AgentType.Test, testInput);

        // Mark one as completed with execution time
        codeTask1.Status = AgentTaskStatus.Completed;
        codeTask1.StartedAt = DateTime.UtcNow.AddSeconds(-30);
        codeTask1.CompletedAt = DateTime.UtcNow;
        _dbContext.AgentTasks.Update(codeTask1);
        await _dbContext.SaveChangesAsync();

        // Act
        var stats = await _orchestratorService.GetStatisticsAsync();
        var codeStats = await _orchestratorService.GetStatisticsAsync(agentType: AgentType.Code);

        // Assert
        Assert.Equal(3, stats["TotalTasks"]);
        Assert.Equal(2, stats["PendingTasks"]);
        Assert.Equal(1, stats["CompletedTasks"]);
        Assert.True(stats.ContainsKey("AverageExecutionTimeSeconds"));
        Assert.True(stats.ContainsKey("SuccessRate"));

        Assert.Equal(2, codeStats["TotalTasks"]);
        Assert.Equal(1, codeStats["PendingTasks"]);
        Assert.Equal(1, codeStats["CompletedTasks"]);
    }

    [Fact]
    public async Task HistoryAuditTrail_CompleteAuditOfTaskChanges()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Audit test" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        // Act - Record multiple actions
        var actions = new[]
        {
            ("Assigned", AgentTaskStatus.Pending, "Task assigned to agent pool"),
            ("Started", AgentTaskStatus.Running, "Agent started execution"),
            ("Processing", AgentTaskStatus.Running, "Processing implementation"),
            ("Completed", AgentTaskStatus.Completed, "Task completed successfully")
        };

        foreach (var (action, status, reason) in actions)
        {
            await _orchestratorService.RecordActionAsync(
                task.TaskId, action, status, reason, $"Details for {action}");
        }

        // Act - Get full history
        var history = await _orchestratorService.GetTaskHistoryAsync(task.TaskId);

        // Assert
        Assert.NotEmpty(history);
        Assert.True(history.Count >= actions.Length + 1); // +1 for creation

        // Verify chronological order
        for (int i = 1; i < history.Count; i++)
        {
            Assert.True(history[i].Timestamp >= history[i - 1].Timestamp);
        }

        // Verify all statuses are recorded
        var statuses = history.Select(h => h.StatusAfterAction).Distinct();
        Assert.True(statuses.Count() > 1);
    }
}
