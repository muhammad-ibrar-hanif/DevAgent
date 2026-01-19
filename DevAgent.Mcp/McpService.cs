using DevAgent.Shared.Configuration;
using Microsoft.Extensions.Logging;

namespace DevAgent.Mcp;

/// <summary>
/// Implements Model Context Protocol for model and tool selection.
/// Only project allowed to select LLM models or tools.
/// </summary>
public class McpService : IMcpService
{
    private readonly LlmOptions _llmOptions;
    private readonly ILogger<McpService> _logger;
    private readonly List<string> _registeredTools;

    public McpService(LlmOptions llmOptions, ILogger<McpService> logger)
    {
        _llmOptions = llmOptions;
        _logger = logger;
        _registeredTools = new List<string>();
    }

    public string SelectChatModel()
    {
        _logger.LogInformation("Selecting chat model: {Model}", _llmOptions.ChatModel);
        return _llmOptions.ChatModel;
    }

    public string SelectEmbeddingModel()
    {
        _logger.LogInformation("Selecting embedding model: {Model}", _llmOptions.EmbeddingModel);
        return _llmOptions.EmbeddingModel;
    }

    public void RegisterTool(string toolName, string description)
    {
        if (!_registeredTools.Contains(toolName))
        {
            _registeredTools.Add(toolName);
            _logger.LogInformation("Tool registered: {ToolName} - {Description}", toolName, description);
        }
    }

    public List<string> ListTools()
    {
        return new List<string>(_registeredTools);
    }
}
