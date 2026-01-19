using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace DevAgent.Orchestrator;

/// <summary>
/// Represents information about an available LLM model.
/// </summary>
public class ModelInfo
{
    /// <summary>Gets or sets the model identifier (e.g., "qwen2.5-coder-14b").</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>Gets or sets the model name for display.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the model's context window size.</summary>
    public int ContextWindow { get; set; }

    /// <summary>Gets or sets the model's primary purpose (code, chat, reasoning, etc.).</summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the model is currently available.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>Gets or sets the inference speed (tokens per second).</summary>
    public float InferenceSpeed { get; set; }
}

/// <summary>
/// Represents information about an available tool accessible via MCP.
/// </summary>
public class ToolInfo
{
    /// <summary>Gets or sets the tool identifier.</summary>
    public string ToolId { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool's input schema (JSON schema).</summary>
    public string InputSchema { get; set; } = string.Empty;

    /// <summary>Gets or sets the tool's output schema (JSON schema).</summary>
    public string OutputSchema { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the tool is currently available.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>Gets or sets the MCP provider/server hosting this tool.</summary>
    public string McpProvider { get; set; } = string.Empty;
}

/// <summary>
/// Service for selecting appropriate models and tools from MCP (Model Context Protocol).
/// Integrates with the local LM Studio runtime and other MCP-compatible services.
/// </summary>
public interface IMcpIntegrationService
{
    /// <summary>
    /// Gets the list of available LLM models.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of available models.</returns>
    Task<List<ModelInfo>> GetAvailableModelsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Selects the best model for a specific task based on agent type and complexity.
    /// </summary>
    /// <param name="agentType">The agent type making the request.</param>
    /// <param name="taskComplexity">The task complexity (low, medium, high).</param>
    /// <param name="requiredCapabilities">Optional list of required capabilities (e.g., "code-generation", "reasoning").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The selected model info, or null if no suitable model is available.</returns>
    Task<ModelInfo?> SelectModelAsync(AgentType agentType, string taskComplexity, List<string>? requiredCapabilities = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the list of available tools from all MCP providers.
    /// </summary>
    /// <param name="toolCategory">Optional: filter by tool category (e.g., "file-system", "code-analysis").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of available tools.</returns>
    Task<List<ToolInfo>> GetAvailableToolsAsync(string? toolCategory = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Calls a specific tool via MCP with the given input.
    /// </summary>
    /// <param name="toolId">The tool identifier.</param>
    /// <param name="input">The input parameters as JSON.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tool output as JSON.</returns>
    Task<string> CallToolAsync(string toolId, string input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invokes an LLM model for inference with the given prompt.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <param name="prompt">The input prompt.</param>
    /// <param name="parameters">Optional parameters (temperature, max_tokens, etc.).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The model's response.</returns>
    Task<string> InvokeModelAsync(string modelId, string prompt, Dictionary<string, object>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the health/status of all MCP providers and models.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary of provider status information.</returns>
    Task<Dictionary<string, object>> CheckStatusAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of MCP integration service.
/// Communicates with local LM Studio and other MCP-compatible services.
/// </summary>
public class McpIntegrationService : IMcpIntegrationService
{
    private readonly ILogger<McpIntegrationService> _logger;
    private readonly HttpClient _httpClient;

    // Local LM Studio default endpoint
    private const string LmStudioBaseUrl = "http://localhost:8000";

    public McpIntegrationService(
        ILogger<McpIntegrationService> logger,
        HttpClient httpClient)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<List<ModelInfo>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Fetching available models from LM Studio");

            // For now, return hardcoded models available in local LM Studio
            // In production, this would query the LM Studio API
            var models = new List<ModelInfo>
            {
                new ModelInfo
                {
                    ModelId = "qwen2.5-coder-14b",
                    Name = "Qwen 2.5 Coder 14B",
                    ContextWindow = 32768,
                    Purpose = "code-generation",
                    IsAvailable = true,
                    InferenceSpeed = 15.5f
                },
                new ModelInfo
                {
                    ModelId = "qwen2.5-coder-7b",
                    Name = "Qwen 2.5 Coder 7B",
                    ContextWindow = 32768,
                    Purpose = "code-generation",
                    IsAvailable = true,
                    InferenceSpeed = 25.0f
                },
                new ModelInfo
                {
                    ModelId = "qwen2.5-32b",
                    Name = "Qwen 2.5 32B",
                    ContextWindow = 32768,
                    Purpose = "reasoning",
                    IsAvailable = true,
                    InferenceSpeed = 8.0f
                }
            };

            _logger.LogInformation("Found {Count} available models", models.Count);
            return models;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching available models");
            return new List<ModelInfo>();
        }
    }

    public async Task<ModelInfo?> SelectModelAsync(
        AgentType agentType,
        string taskComplexity,
        List<string>? requiredCapabilities = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Selecting model for agent {AgentType} with complexity {Complexity}",
                agentType, taskComplexity);

            var availableModels = await GetAvailableModelsAsync(cancellationToken);

            // Selection logic based on agent type and complexity
            ModelInfo? selected = null;

            if (agentType == AgentType.Code || agentType == AgentType.Review)
            {
                // Prefer large models for code-related tasks
                if (taskComplexity == "high")
                {
                    selected = availableModels.FirstOrDefault(m =>
                        m.Purpose.Contains("code") && m.ContextWindow >= 32768 && m.IsAvailable);
                }
                else
                {
                    // Use faster smaller model for simple tasks
                    selected = availableModels.FirstOrDefault(m =>
                        m.Purpose.Contains("code") && m.IsAvailable);
                }
            }
            else if (agentType == AgentType.Debug || agentType == AgentType.Domain)
            {
                // Prefer reasoning models
                selected = availableModels.FirstOrDefault(m =>
                    m.Purpose.Contains("reasoning") && m.IsAvailable);
            }
            else
            {
                // Default: use best available model
                selected = availableModels.OrderByDescending(m => m.InferenceSpeed)
                    .FirstOrDefault(m => m.IsAvailable);
            }

            if (selected != null)
            {
                _logger.LogInformation("Selected model {ModelId} for agent {AgentType}",
                    selected.ModelId, agentType);
            }
            else
            {
                _logger.LogWarning("No suitable model found for agent {AgentType}", agentType);
            }

            return selected;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error selecting model for agent {AgentType}", agentType);
            return null;
        }
    }

    public async Task<List<ToolInfo>> GetAvailableToolsAsync(
        string? toolCategory = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Fetching available tools from MCP providers");

            // Return common tools available in DevAgent ecosystem
            var tools = new List<ToolInfo>
            {
                new ToolInfo
                {
                    ToolId = "file-read",
                    Name = "Read File",
                    Description = "Read contents of a file",
                    InputSchema = "{\"type\": \"object\", \"properties\": {\"path\": {\"type\": \"string\"}}}",
                    OutputSchema = "{\"type\": \"object\", \"properties\": {\"content\": {\"type\": \"string\"}}}",
                    IsAvailable = true,
                    McpProvider = "filesystem"
                },
                new ToolInfo
                {
                    ToolId = "file-write",
                    Name = "Write File",
                    Description = "Write content to a file",
                    InputSchema = "{\"type\": \"object\", \"properties\": {\"path\": {\"type\": \"string\"}, \"content\": {\"type\": \"string\"}}}",
                    OutputSchema = "{\"type\": \"object\", \"properties\": {\"success\": {\"type\": \"boolean\"}}}",
                    IsAvailable = true,
                    McpProvider = "filesystem"
                },
                new ToolInfo
                {
                    ToolId = "execute-shell",
                    Name = "Execute Shell Command",
                    Description = "Execute a shell command",
                    InputSchema = "{\"type\": \"object\", \"properties\": {\"command\": {\"type\": \"string\"}}}",
                    OutputSchema = "{\"type\": \"object\", \"properties\": {\"stdout\": {\"type\": \"string\"}, \"stderr\": {\"type\": \"string\"}, \"exitCode\": {\"type\": \"integer\"}}}",
                    IsAvailable = true,
                    McpProvider = "shell"
                },
                new ToolInfo
                {
                    ToolId = "query-memory",
                    Name = "Query DevAgent Memory",
                    Description = "Query the memory system for past decisions and context",
                    InputSchema = "{\"type\": \"object\", \"properties\": {\"query\": {\"type\": \"string\"}, \"topK\": {\"type\": \"integer\"}}}",
                    OutputSchema = "{\"type\": \"array\", \"items\": {\"type\": \"object\"}}",
                    IsAvailable = true,
                    McpProvider = "memory"
                }
            };

            if (!string.IsNullOrEmpty(toolCategory))
            {
                tools = tools.Where(t => t.McpProvider == toolCategory).ToList();
            }

            _logger.LogInformation("Found {Count} available tools", tools.Count);
            return tools;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching available tools");
            return new List<ToolInfo>();
        }
    }

    public async Task<string> CallToolAsync(
        string toolId,
        string input,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Calling tool {ToolId} with input: {Input}", toolId, input);

            // Placeholder implementation
            // In production, this would route to the appropriate MCP provider
            var result = new
            {
                toolId = toolId,
                status = "success",
                output = "Tool execution result"
            };

            return JsonSerializer.Serialize(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling tool {ToolId}", toolId);
            throw;
        }
    }

    public async Task<string> InvokeModelAsync(
        string modelId,
        string prompt,
        Dictionary<string, object>? parameters = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Invoking model {ModelId}", modelId);

            // Placeholder implementation
            // In production, this would call LM Studio API or other MCP model provider
            var response = new
            {
                model = modelId,
                prompt = prompt,
                response = "Model inference result",
                stop_reason = "stop",
                usage = new { prompt_tokens = 100, completion_tokens = 50 }
            };

            return JsonSerializer.Serialize(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invoking model {ModelId}", modelId);
            throw;
        }
    }

    public async Task<Dictionary<string, object>> CheckStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Checking MCP status");

            var status = new Dictionary<string, object>
            {
                ["lm-studio"] = new { available = true, models_loaded = 3 },
                ["filesystem"] = new { available = true },
                ["shell"] = new { available = true },
                ["memory"] = new { available = true },
                ["timestamp"] = DateTime.UtcNow
            };

            return status;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking MCP status");
            throw;
        }
    }
}
