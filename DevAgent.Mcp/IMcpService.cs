namespace DevAgent.Mcp;

/// <summary>
/// Interface for Model Context Protocol (MCP) operations.
/// Sole project allowed to select LLM models and tools.
/// </summary>
public interface IMcpService
{
    /// <summary>
    /// Selects and configures the chat completion model via LM Studio.
    /// </summary>
    string SelectChatModel();

    /// <summary>
    /// Selects and configures the embedding model via LM Studio.
    /// </summary>
    string SelectEmbeddingModel();

    /// <summary>
    /// Registers a tool for the MCP.
    /// </summary>
    void RegisterTool(string toolName, string description);

    /// <summary>
    /// Lists all available tools.
    /// </summary>
    List<string> ListTools();
}
