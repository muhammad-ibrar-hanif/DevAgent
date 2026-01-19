using Xunit;
using Moq;
using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Mcp.Tests;

/// <summary>
/// Unit tests for ModelRegistry and model selection logic.
/// </summary>
public class ModelRegistryTests
{
    private Mock<ILogger<ModelRegistry>> _mockLogger;
    private ModelRegistry _registry;

    public ModelRegistryTests()
    {
        _mockLogger = new Mock<ILogger<ModelRegistry>>();
        _registry = new ModelRegistry(_mockLogger.Object);
    }

    [Fact]
    public void Constructor_InitializesDefaultModels()
    {
        var models = _registry.GetAllModels();
        
        Assert.NotEmpty(models);
        Assert.Contains(models, m => m.ModelId == "qwen2.5-coder-14b");
    }

    [Fact]
    public void RegisterModel_AddsNewModel()
    {
        var model = new ModelInfo
        {
            ModelId = "test-model",
            Name = "Test Model",
            Purpose = "testing",
            IsAvailable = true
        };

        _registry.RegisterModel(model);
        var models = _registry.GetAllModels();

        Assert.Contains(models, m => m.ModelId == "test-model");
    }

    [Fact]
    public void SelectModel_ReturnsModelForCodeGeneration()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code",
            Complexity = "high",
            RequiredCapabilities = new List<string> { "code-generation", "tool-use" }
        };

        var selected = _registry.SelectModel(context);

        Assert.NotNull(selected);
        Assert.Equal("qwen2.5-coder-14b", selected.ModelId);
    }

    [Fact]
    public void GetModelCandidates_RanksModels()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code",
            Complexity = "high"
        };

        var candidates = _registry.GetModelCandidates(context);

        Assert.NotEmpty(candidates);
        // Verify descending score order
        for (int i = 1; i < candidates.Count; i++)
        {
            Assert.True(candidates[i - 1].Score >= candidates[i].Score);
        }
    }

    [Fact]
    public void SelectModel_AvoidsPriorFailures()
    {
        var context = new TaskContext
        {
            TaskId = "task-2",
            AgentType = "code",
            Complexity = "medium",
            PriorFailures = new List<string> { "qwen2.5-coder-14b" }
        };

        var candidates = _registry.GetModelCandidates(context);

        // The prior failure should reduce score for that model
        if (candidates.Count > 0)
        {
            var failedModel = candidates.FirstOrDefault(c => c.Model.ModelId == "qwen2.5-coder-14b");
            if (failedModel != null)
            {
                // Should be lower score than others
                Assert.True(failedModel.Score < 50);
            }
        }
    }
}

/// <summary>
/// Unit tests for ToolRegistry and tool selection logic.
/// </summary>
public class ToolRegistryTests
{
    private Mock<ILogger<ToolRegistry>> _mockLogger;
    private ToolRegistry _registry;

    public ToolRegistryTests()
    {
        _mockLogger = new Mock<ILogger<ToolRegistry>>();
        _registry = new ToolRegistry(_mockLogger.Object);
    }

    [Fact]
    public void Constructor_InitializesDefaultTools()
    {
        var tools = _registry.GetAllTools();

        Assert.NotEmpty(tools);
        Assert.Contains(tools, t => t.ToolId == "msbuild");
        Assert.Contains(tools, t => t.ToolId == "dotnet-test");
        Assert.Contains(tools, t => t.ToolId == "memory-query");
    }

    [Fact]
    public void GetToolsByCategory_FiltersByCategory()
    {
        var buildTools = _registry.GetToolsByCategory("build");

        Assert.NotEmpty(buildTools);
        Assert.All(buildTools, t => Assert.Equal("build", t.Category));
    }

    [Fact]
    public void SelectTools_ForCodeAgent()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code"
        };

        var tools = _registry.SelectTools(context);

        Assert.NotEmpty(tools);
        Assert.Contains(tools, t => t.Category == "build" || t.Category == "analysis" || t.Category == "memory");
    }

    [Fact]
    public void SelectTools_ForTestAgent()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "test"
        };

        var tools = _registry.SelectTools(context);

        Assert.NotEmpty(tools);
        Assert.Contains(tools, t => t.Category == "test" || t.Category == "build" || t.Category == "memory");
    }

    [Fact]
    public async Task InvokeToolAsync_CallsHandler()
    {
        var request = new ToolInvocationRequest
        {
            ToolId = "memory-query",
            InputJson = """{"query": "test", "topK": 5}"""
        };

        var result = await _registry.InvokeToolAsync(request);

        // Memory-query tool should return success (it's a placeholder)
        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.True(result.ExecutionTimeMs >= 0);
    }

    [Fact]
    public async Task InvokeToolAsync_InvalidToolId()
    {
        var request = new ToolInvocationRequest
        {
            ToolId = "invalid-tool",
            InputJson = "{}"
        };

        var result = await _registry.InvokeToolAsync(request);

        Assert.False(result.Success);
        Assert.NotNull(result.ErrorMessage);
    }
}

/// <summary>
/// Unit tests for McpService.
/// </summary>
public class McpServiceTests
{
    private Mock<IModelRegistry> _mockModelRegistry;
    private Mock<IToolRegistry> _mockToolRegistry;
    private Mock<ILogger<McpService>> _mockLogger;
    private Mock<IMemoryRepository> _mockMemoryRepository;
    private McpService _service;

    public McpServiceTests()
    {
        _mockModelRegistry = new Mock<IModelRegistry>();
        _mockToolRegistry = new Mock<IToolRegistry>();
        _mockLogger = new Mock<ILogger<McpService>>();
        _mockMemoryRepository = new Mock<IMemoryRepository>();

        _service = new McpService(
            _mockModelRegistry.Object,
            _mockToolRegistry.Object,
            _mockLogger.Object,
            _mockMemoryRepository.Object);
    }

    [Fact]
    public async Task SelectModelAsync_ReturnsModelDecision()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code"
        };

        var model = new ModelInfo { ModelId = "test-model", Purpose = "code" };
        _mockModelRegistry.Setup(r => r.SelectModel(It.IsAny<TaskContext>()))
            .Returns(model);

        var decision = await _service.SelectModelAsync(context);

        Assert.NotNull(decision);
        Assert.Equal("task-1", decision.TaskId);
        Assert.NotEmpty(decision.Reason);
    }

    [Fact]
    public async Task SelectToolsAsync_ReturnsToolDecisions()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code"
        };

        var tools = new List<ToolInfo>
        {
            new ToolInfo { ToolId = "tool-1", Name = "Tool 1", Category = "build" }
        };

        _mockToolRegistry.Setup(r => r.SelectTools(It.IsAny<TaskContext>()))
            .Returns(tools);

        var decisions = await _service.SelectToolsAsync(context);

        Assert.NotEmpty(decisions);
        Assert.Single(decisions);
    }

    [Fact]
    public async Task GetSelectionAsync_ReturnsCompleteSelection()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code"
        };

        var model = new ModelInfo { ModelId = "test-model", Purpose = "code" };
        var tools = new List<ToolInfo>
        {
            new ToolInfo { ToolId = "tool-1", Name = "Tool 1" }
        };

        _mockModelRegistry.Setup(r => r.SelectModel(It.IsAny<TaskContext>()))
            .Returns(model);
        _mockToolRegistry.Setup(r => r.SelectTools(It.IsAny<TaskContext>()))
            .Returns(tools);
        _mockModelRegistry.Setup(r => r.GetAllModels())
            .Returns(new List<ModelInfo> { model });
        _mockToolRegistry.Setup(r => r.GetAllTools())
            .Returns(tools);

        var selection = await _service.GetSelectionAsync(context);

        Assert.NotNull(selection);
        Assert.True(selection.IsValid);
        Assert.NotNull(selection.SelectedModel);
        Assert.NotEmpty(selection.SelectedTools);
    }

    [Fact]
    public async Task GetHealthAsync_ReturnsHealthStatus()
    {
        _mockModelRegistry.Setup(r => r.GetAllModels())
            .Returns(new List<ModelInfo> { new() { IsAvailable = true } });
        _mockToolRegistry.Setup(r => r.GetAllTools())
            .Returns(new List<ToolInfo> { new() { IsAvailable = true } });

        var health = await _service.GetHealthAsync();

        Assert.NotNull(health);
        Assert.True(health.ContainsKey("status"));
        Assert.Equal("healthy", health["status"]);
        Assert.True(health.ContainsKey("availableModels"));
    }
}

/// <summary>
/// Unit tests for ModelSelectionEngine.
/// </summary>
public class ModelSelectionEngineTests
{
    private Mock<IModelRegistry> _mockRegistry;
    private Mock<ILogger<ModelSelectionEngine>> _mockLogger;
    private ModelSelectionEngine _engine;

    public ModelSelectionEngineTests()
    {
        _mockRegistry = new Mock<IModelRegistry>();
        _mockLogger = new Mock<ILogger<ModelSelectionEngine>>();
        _engine = new ModelSelectionEngine(_mockRegistry.Object, _mockLogger.Object);
    }

    [Fact]
    public void SelectModelWithReasoning_GeneratesReasonText()
    {
        var context = new TaskContext
        {
            TaskId = "task-1",
            AgentType = "code",
            Complexity = "high"
        };

        var model = new ModelInfo
        {
            ModelId = "test-model",
            Purpose = "code",
            ContextWindowTokens = 32768
        };

        _mockRegistry.Setup(r => r.SelectModel(It.IsAny<TaskContext>()))
            .Returns(model);

        var decision = _engine.SelectModelWithReasoning(context);

        Assert.NotNull(decision);
        Assert.Equal("test-model", decision.ModelSelected);
        Assert.NotEmpty(decision.Reason);
    }
}
