using Xunit;
using Moq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Orchestrator.Tests;

/// <summary>
/// Unit tests for OrchestratorService.
/// Tests task creation, persistence, status tracking, and lifecycle management.
/// </summary>
public class OrchestratorServiceTests : IAsyncLifetime
{
    private OrchestratorDbContext _dbContext;
    private Mock<IMemoryRepository> _mockMemoryRepository;
    private Mock<ILogger<OrchestratorService>> _mockLogger;
    private OrchestratorService _orchestratorService;

    public async Task InitializeAsync()
    {
        // Create test database context with unique name
        var testDbName = $"DevAgentOrchestrator_Test_{Guid.NewGuid():N}";
        var testConnectionString = $@"Server=.\SQLEXPRESS;Database={testDbName};Trusted_Connection=True;TrustServerCertificate=True;";

        var options = new DbContextOptionsBuilder<OrchestratorDbContext>()
            .UseSqlServer(testConnectionString)
            .Options;

        _dbContext = new OrchestratorDbContext(options);

        // Create database and schema
        await _dbContext.Database.EnsureCreatedAsync();

        // Setup mocks
        _mockMemoryRepository = new Mock<IMemoryRepository>();
        _mockLogger = new Mock<ILogger<OrchestratorService>>();

        // Create service
        _orchestratorService = new OrchestratorService(
            _dbContext,
            _mockMemoryRepository.Object,
            _mockLogger.Object);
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
    public async Task CreateTaskAsync_WithValidInput_CreatesTask()
    {
        // Arrange
        var agentType = AgentType.Code;
        var input = new AgentTaskInput
        {
            Description = "Generate code for user service",
            Parameters = new Dictionary<string, object> { ["language"] = "C#" }
        };

        // Act
        var task = await _orchestratorService.CreateTaskAsync(agentType, input);

        // Assert
        Assert.NotNull(task);
        Assert.NotEmpty(task.TaskId);
        Assert.Equal(agentType, task.AgentType);
        Assert.Equal(AgentTaskStatus.Pending, task.Status);
        Assert.NotNull(task.Input);
    }

    [Fact]
    public async Task GetTaskAsync_WithExistingTaskId_ReturnsTask()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var createdTask = await _orchestratorService.CreateTaskAsync(AgentType.Test, input);

        // Act
        var retrievedTask = await _orchestratorService.GetTaskAsync(createdTask.TaskId);

        // Assert
        Assert.NotNull(retrievedTask);
        Assert.Equal(createdTask.TaskId, retrievedTask.TaskId);
        Assert.Equal(AgentType.Test, retrievedTask.AgentType);
    }

    [Fact]
    public async Task GetTaskAsync_WithNonExistentTaskId_ReturnsNull()
    {
        // Act
        var task = await _orchestratorService.GetTaskAsync("non-existent-id");

        // Assert
        Assert.Null(task);
    }

    [Fact]
    public async Task GetTasksByStatusAsync_ReturnsTasksWithMatchingStatus()
    {
        // Arrange
        var input1 = new AgentTaskInput { Description = "Task 1" };
        var input2 = new AgentTaskInput { Description = "Task 2" };

        await _orchestratorService.CreateTaskAsync(AgentType.Code, input1);
        await _orchestratorService.CreateTaskAsync(AgentType.Test, input2);

        // Act
        var pendingTasks = await _orchestratorService.GetTasksByStatusAsync(AgentTaskStatus.Pending);

        // Assert
        Assert.Equal(2, pendingTasks.Count);
        Assert.All(pendingTasks, t => Assert.Equal(AgentTaskStatus.Pending, t.Status));
    }

    [Fact]
    public async Task GetTasksByStatusAsync_WithAgentTypeFilter_ReturnsFiltredTasks()
    {
        // Arrange
        var input1 = new AgentTaskInput { Description = "Code task" };
        var input2 = new AgentTaskInput { Description = "Test task" };

        await _orchestratorService.CreateTaskAsync(AgentType.Code, input1);
        await _orchestratorService.CreateTaskAsync(AgentType.Test, input2);

        // Act
        var codeTasks = await _orchestratorService.GetTasksByStatusAsync(
            AgentTaskStatus.Pending, agentType: AgentType.Code);

        // Assert
        Assert.Single(codeTasks);
        Assert.Equal(AgentType.Code, codeTasks[0].AgentType);
    }

    [Fact]
    public async Task RecordActionAsync_CreatesHistoryEntry()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        // Act
        var history = await _orchestratorService.RecordActionAsync(
            task.TaskId,
            "TestAction",
            AgentTaskStatus.Running,
            "Testing history recording",
            "Test details");

        // Assert
        Assert.NotNull(history);
        Assert.Equal(task.TaskId, history.TaskId);
        Assert.Equal("TestAction", history.ActionTaken);
        Assert.Equal(AgentTaskStatus.Running, history.StatusAfterAction);
    }

    [Fact]
    public async Task GetTaskHistoryAsync_ReturnsTaskHistory()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        await _orchestratorService.RecordActionAsync(
            task.TaskId, "Step1", AgentTaskStatus.Running, "First step");
        await _orchestratorService.RecordActionAsync(
            task.TaskId, "Step2", AgentTaskStatus.Completed, "Second step");

        // Act
        var history = await _orchestratorService.GetTaskHistoryAsync(task.TaskId);

        // Assert
        Assert.NotEmpty(history);
        Assert.True(history.Count >= 3); // Creation + 2 recorded actions
        Assert.All(history, h => Assert.Equal(task.TaskId, h.TaskId));
    }

    [Fact]
    public async Task RetryTaskAsync_WithFailedTask_ResetsStatus()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        // Simulate task failure
        var mockAgent = new Mock<IAgent>();
        mockAgent.Setup(a => a.AgentType).Returns(AgentType.Code);
        mockAgent.Setup(a => a.AgentName).Returns("TestCodeAgent");

        await _orchestratorService.DispatchTaskAsync(task.TaskId, mockAgent.Object);

        // Update to failed status
        var failedTask = await _orchestratorService.GetTaskAsync(task.TaskId);
        failedTask.Status = AgentTaskStatus.Failed;
        failedTask.ErrorMessage = "Test failure";
        _dbContext.AgentTasks.Update(failedTask);
        await _dbContext.SaveChangesAsync();

        // Act
        var retriedTask = await _orchestratorService.RetryTaskAsync(
            task.TaskId, "Retrying after initial failure");

        // Assert
        Assert.NotNull(retriedTask);
        Assert.Equal(AgentTaskStatus.Pending, retriedTask.Status);
        Assert.Null(retriedTask.ErrorMessage);
        Assert.Equal(1, retriedTask.RetryCount);
    }

    [Fact]
    public async Task RetryTaskAsync_ExceedsMaxRetries_ReturnsNull()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        task.Status = AgentTaskStatus.Failed;
        task.RetryCount = 3; // Set to max retries (default 3)
        _dbContext.AgentTasks.Update(task);
        await _dbContext.SaveChangesAsync();

        // Act
        var result = await _orchestratorService.RetryTaskAsync(task.TaskId, "Retry attempt");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task CancelTaskAsync_CancelsRunningTask()
    {
        // Arrange
        var input = new AgentTaskInput { Description = "Test task" };
        var task = await _orchestratorService.CreateTaskAsync(AgentType.Code, input);

        var mockAgent = new Mock<IAgent>();
        mockAgent.Setup(a => a.AgentType).Returns(AgentType.Code);
        mockAgent.Setup(a => a.AgentName).Returns("TestCodeAgent");

        await _orchestratorService.DispatchTaskAsync(task.TaskId, mockAgent.Object);

        // Act
        var cancelledTask = await _orchestratorService.CancelTaskAsync(
            task.TaskId, "User requested cancellation");

        // Assert
        Assert.NotNull(cancelledTask);
        Assert.Equal(AgentTaskStatus.Cancelled, cancelledTask.Status);
        Assert.NotNull(cancelledTask.CompletedAt);
    }

    [Fact]
    public async Task GetStatisticsAsync_ReturnsTaskMetrics()
    {
        // Arrange
        var input1 = new AgentTaskInput { Description = "Task 1" };
        var input2 = new AgentTaskInput { Description = "Task 2" };
        var input3 = new AgentTaskInput { Description = "Task 3" };

        await _orchestratorService.CreateTaskAsync(AgentType.Code, input1);
        var task2 = await _orchestratorService.CreateTaskAsync(AgentType.Test, input2);
        await _orchestratorService.CreateTaskAsync(AgentType.Code, input3);

        // Mark one as completed
        task2.Status = AgentTaskStatus.Completed;
        task2.StartedAt = DateTime.UtcNow.AddSeconds(-10);
        task2.CompletedAt = DateTime.UtcNow;
        _dbContext.AgentTasks.Update(task2);
        await _dbContext.SaveChangesAsync();

        // Act
        var stats = await _orchestratorService.GetStatisticsAsync();

        // Assert
        Assert.NotNull(stats);
        Assert.Equal(3, stats["TotalTasks"]);
        Assert.Equal(2, stats["PendingTasks"]);
        Assert.Equal(1, stats["CompletedTasks"]);
    }

    [Fact]
    public async Task InitializeDatabaseAsync_CreatesSchema()
    {
        // Act
        await _orchestratorService.InitializeDatabaseAsync();

        // Assert - verify tables exist by attempting a query
        var count = await _dbContext.AgentTasks.CountAsync();
        Assert.Equal(0, count);
    }
}

/// <summary>
/// Unit tests for TaskPlanner.
/// Tests task decomposition and plan validation.
/// </summary>
public class TaskPlannerTests
{
    [Fact]
    public void ValidatePlan_WithValidPlan_ReturnsNoErrors()
    {
        // Arrange
        var mockKernel = new Mock<Microsoft.SemanticKernel.Kernel>();
        var mockLogger = new Mock<ILogger<TaskPlanner>>();
        var planner = new TaskPlanner(mockKernel.Object, mockLogger.Object);

        var plan = new List<PlannedTask>
        {
            new PlannedTask { Sequence = 1, Agent = AgentType.Requirement, Description = "Task 1", DependsOn = new() },
            new PlannedTask { Sequence = 2, Agent = AgentType.Domain, Description = "Task 2", DependsOn = new() { 1 } },
            new PlannedTask { Sequence = 3, Agent = AgentType.Code, Description = "Task 3", DependsOn = new() { 1, 2 } }
        };

        // Act
        var errors = planner.ValidatePlan(plan);

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void ValidatePlan_WithGapInSequence_ReturnError()
    {
        // Arrange
        var mockKernel = new Mock<Microsoft.SemanticKernel.Kernel>();
        var mockLogger = new Mock<ILogger<TaskPlanner>>();
        var planner = new TaskPlanner(mockKernel.Object, mockLogger.Object);

        var plan = new List<PlannedTask>
        {
            new PlannedTask { Sequence = 1, Agent = AgentType.Code, Description = "Task 1", DependsOn = new() },
            new PlannedTask { Sequence = 3, Agent = AgentType.Test, Description = "Task 3", DependsOn = new() { 1 } }
        };

        // Act
        var errors = planner.ValidatePlan(plan);

        // Assert
        Assert.NotEmpty(errors);
        Assert.Contains("not contiguous", string.Join(" ", errors));
    }

    [Fact]
    public void ValidatePlan_WithInvalidDependency_ReturnsError()
    {
        // Arrange
        var mockKernel = new Mock<Microsoft.SemanticKernel.Kernel>();
        var mockLogger = new Mock<ILogger<TaskPlanner>>();
        var planner = new TaskPlanner(mockKernel.Object, mockLogger.Object);

        var plan = new List<PlannedTask>
        {
            new PlannedTask { Sequence = 1, Agent = AgentType.Code, Description = "Task 1", DependsOn = new() },
            new PlannedTask { Sequence = 2, Agent = AgentType.Test, Description = "Task 2", DependsOn = new() { 5 } }
        };

        // Act
        var errors = planner.ValidatePlan(plan);

        // Assert
        Assert.NotEmpty(errors);
        Assert.Contains("non-existent", string.Join(" ", errors).ToLower());
    }

    [Fact]
    public void ValidatePlan_WithBackwardDependency_ReturnsError()
    {
        // Arrange
        var mockKernel = new Mock<Microsoft.SemanticKernel.Kernel>();
        var mockLogger = new Mock<ILogger<TaskPlanner>>();
        var planner = new TaskPlanner(mockKernel.Object, mockLogger.Object);

        var plan = new List<PlannedTask>
        {
            new PlannedTask { Sequence = 1, Agent = AgentType.Code, Description = "Task 1", DependsOn = new() },
            new PlannedTask { Sequence = 2, Agent = AgentType.Test, Description = "Task 2", DependsOn = new() { 2, 3 } },
            new PlannedTask { Sequence = 3, Agent = AgentType.Review, Description = "Task 3", DependsOn = new() }
        };

        // Act
        var errors = planner.ValidatePlan(plan);

        // Assert
        Assert.NotEmpty(errors);
    }
}

/// <summary>
/// Unit tests for TaskDispatcher.
/// Tests task dispatching and execution tracking.
/// </summary>
public class TaskDispatcherTests
{
    [Fact]
    public async Task DispatchAsync_WithValidAgent_ExecutesTask()
    {
        // Arrange
        var mockLogger = new Mock<ILogger<TaskDispatcher>>();
        var mockMcpService = new Mock<IMcpIntegrationService>();
        var dispatcher = new TaskDispatcher(mockLogger.Object, mockMcpService.Object);

        var mockOrchestratorService = new Mock<IOrchestratorService>();
        var mockAgent = new Mock<IAgent>();

        var task = new AgentTask
        {
            TaskId = "task-1",
            AgentType = AgentType.Code,
            Status = AgentTaskStatus.Pending,
            Input = @"{ ""description"": ""Test"", ""parameters"": {} }"
        };

        mockOrchestratorService
            .Setup(s => s.DispatchTaskAsync(task.TaskId, mockAgent.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentTask { TaskId = task.TaskId, Status = AgentTaskStatus.Running });

        mockAgent.Setup(a => a.CanHandle(It.IsAny<AgentTaskInput>())).Returns(true);
        mockAgent.Setup(a => a.ExecuteAsync(It.IsAny<string>(), It.IsAny<AgentTaskInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentTaskOutput { Success = true, Result = "Test output" });

        mockOrchestratorService
            .Setup(s => s.RecordActionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<AgentTaskStatus>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TaskHistory());

        var agents = new Dictionary<AgentType, IAgent> { [AgentType.Code] = mockAgent.Object };

        // Act
        var result = await dispatcher.DispatchAsync(mockOrchestratorService.Object, task, agents);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(AgentTaskStatus.Completed, result.Status);
    }

    [Fact]
    public void GetDispatchStatistics_ReturnsMetrics()
    {
        // Arrange
        var mockLogger = new Mock<ILogger<TaskDispatcher>>();
        var mockMcpService = new Mock<IMcpIntegrationService>();
        var dispatcher = new TaskDispatcher(mockLogger.Object, mockMcpService.Object);

        // Act
        var stats = dispatcher.GetDispatchStatistics();

        // Assert
        Assert.NotNull(stats);
        Assert.Contains("TotalDispatched", stats.Keys);
        Assert.Contains("SuccessRate", stats.Keys);
    }
}
