using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Diagnostics;

namespace DevAgent.Mcp;

/// <summary>
/// Manages available tools and their execution.
/// </summary>
public interface IToolRegistry
{
    /// <summary>Gets all registered tools.</summary>
    List<ToolInfo> GetAllTools();

    /// <summary>Gets tools for a specific category.</summary>
    List<ToolInfo> GetToolsByCategory(string category);

    /// <summary>Selects tools appropriate for a task context.</summary>
    List<ToolInfo> SelectTools(TaskContext context);

    /// <summary>Invokes a tool with given input.</summary>
    Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Registers a new tool.</summary>
    void RegisterTool(ToolInfo tool);
}

/// <summary>
/// Implementation of tool registry with built-in tools and execution logic.
/// </summary>
public class ToolRegistry : IToolRegistry
{
    private readonly List<ToolInfo> _tools = new();
    private readonly ILogger<ToolRegistry> _logger;
    private readonly Dictionary<string, Func<ToolInvocationRequest, CancellationToken, Task<ToolInvocationResult>>> _handlers = new();

    public ToolRegistry(ILogger<ToolRegistry> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        
        // Initialize default tools and handlers
        InitializeDefaultTools();
        RegisterHandlers();
    }

    public List<ToolInfo> GetAllTools() => new(_tools);

    public List<ToolInfo> GetToolsByCategory(string category)
    {
        return _tools.Where(t => t.Category == category && t.IsAvailable).ToList();
    }

    public List<ToolInfo> SelectTools(TaskContext context)
    {
        _logger.LogInformation("Selecting tools for agent {AgentType}", context.AgentType);

        var selectedTools = new List<ToolInfo>();

        // Select tools based on agent type
        switch (context.AgentType.ToLower())
        {
            case "code":
            case "codegen":
                // Code agents need build and static analysis tools
                selectedTools.AddRange(GetToolsByCategory("build"));
                selectedTools.AddRange(GetToolsByCategory("analysis"));
                break;

            case "test":
                // Test agents need test and build tools
                selectedTools.AddRange(GetToolsByCategory("test"));
                selectedTools.AddRange(GetToolsByCategory("build"));
                break;

            case "debug":
                // Debug agents need analysis tools
                selectedTools.AddRange(GetToolsByCategory("analysis"));
                break;

            case "review":
                // Review agents need analysis tools
                selectedTools.AddRange(GetToolsByCategory("analysis"));
                break;

            case "devops":
                // DevOps agents need build and git tools
                selectedTools.AddRange(GetToolsByCategory("build"));
                selectedTools.AddRange(GetToolsByCategory("vcs"));
                break;

            default:
                // Default: memory tool
                selectedTools.AddRange(GetToolsByCategory("memory"));
                break;
        }

        // All agents can use memory
        selectedTools.AddRange(_tools.Where(t => t.Category == "memory" && t.IsAvailable).Where(t => !selectedTools.Contains(t)));

        _logger.LogInformation("Selected {Count} tools for {AgentType}: {Tools}",
            selectedTools.Count, context.AgentType, string.Join(", ", selectedTools.Select(t => t.Name)));

        return selectedTools;
    }

    public async Task<ToolInvocationResult> InvokeToolAsync(ToolInvocationRequest request, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Invoking tool {ToolId}", request.ToolId);

        if (!_handlers.TryGetValue(request.ToolId, out var handler))
        {
            return new ToolInvocationResult
            {
                Success = false,
                ErrorMessage = $"No handler registered for tool {request.ToolId}"
            };
        }

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var result = await handler(request, cancellationToken);
            stopwatch.Stop();

            result.ExecutionTimeMs = stopwatch.ElapsedMilliseconds;

            _logger.LogInformation("Tool {ToolId} invocation completed in {Duration}ms with success={Success}",
                request.ToolId, result.ExecutionTimeMs, result.Success);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invoking tool {ToolId}", request.ToolId);
            return new ToolInvocationResult
            {
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public void RegisterTool(ToolInfo tool)
    {
        if (tool == null) throw new ArgumentNullException(nameof(tool));
        
        _tools.RemoveAll(t => t.ToolId == tool.ToolId);
        _tools.Add(tool);

        _logger.LogInformation("Registered tool {ToolId}: {Name}", tool.ToolId, tool.Name);
    }

    private void InitializeDefaultTools()
    {
        // MSBuild Tool
        RegisterTool(new ToolInfo
        {
            ToolId = "msbuild",
            Name = "MSBuild",
            Description = "Build .NET projects using MSBuild",
            Category = "build",
            InputSchema = """
            {
              "type": "object",
              "properties": {
                "projectPath": { "type": "string", "description": "Path to .csproj or .sln file" },
                "configuration": { "type": "string", "description": "Debug or Release" },
                "platform": { "type": "string", "description": "Any CPU, x86, x64" }
              },
              "required": ["projectPath"]
            }
            """,
            OutputSchema = """
            {
              "type": "object",
              "properties": {
                "success": { "type": "boolean" },
                "output": { "type": "string" },
                "errors": { "type": "array", "items": { "type": "string" } }
              }
            }
            """,
            IsAvailable = true,
            TimeoutSeconds = 600
        });

        // DotNet Test Tool
        RegisterTool(new ToolInfo
        {
            ToolId = "dotnet-test",
            Name = "DotNet Test",
            Description = "Run unit tests using dotnet test",
            Category = "test",
            InputSchema = """
            {
              "type": "object",
              "properties": {
                "projectPath": { "type": "string", "description": "Path to test project" },
                "filter": { "type": "string", "description": "Test filter expression" },
                "verbosity": { "type": "string", "description": "quiet, normal, detailed" }
              },
              "required": ["projectPath"]
            }
            """,
            OutputSchema = """
            {
              "type": "object",
              "properties": {
                "passed": { "type": "integer" },
                "failed": { "type": "integer" },
                "skipped": { "type": "integer" },
                "output": { "type": "string" }
              }
            }
            """,
            IsAvailable = true,
            TimeoutSeconds = 300
        });

        // Static Analysis Tool
        RegisterTool(new ToolInfo
        {
            ToolId = "static-analysis",
            Name = "Static Code Analysis",
            Description = "Analyze code for issues using Roslyn analyzers",
            Category = "analysis",
            InputSchema = """
            {
              "type": "object",
              "properties": {
                "projectPath": { "type": "string", "description": "Path to project" },
                "ruleSet": { "type": "string", "description": "Analyzer rule set to use" }
              },
              "required": ["projectPath"]
            }
            """,
            OutputSchema = """
            {
              "type": "object",
              "properties": {
                "issues": { "type": "array", "items": { "type": "object" } },
                "warningCount": { "type": "integer" },
                "errorCount": { "type": "integer" }
              }
            }
            """,
            IsAvailable = true,
            TimeoutSeconds = 120
        });

        // Memory Query Tool
        RegisterTool(new ToolInfo
        {
            ToolId = "memory-query",
            Name = "Query DevAgent Memory",
            Description = "Query the memory system for past decisions and context",
            Category = "memory",
            InputSchema = """
            {
              "type": "object",
              "properties": {
                "query": { "type": "string", "description": "Search query" },
                "topK": { "type": "integer", "description": "Number of results" },
                "memoryType": { "type": "string", "description": "Memory type to search" }
              },
              "required": ["query"]
            }
            """,
            OutputSchema = """
            {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string" },
                  "content": { "type": "string" },
                  "relevanceScore": { "type": "number" }
                }
              }
            }
            """,
            IsAvailable = true,
            TimeoutSeconds = 30
        });

        // Git Tool (for local repo operations only)
        RegisterTool(new ToolInfo
        {
            ToolId = "git",
            Name = "Git Version Control",
            Description = "Local git operations (status, log, diff) - no remote access",
            Category = "vcs",
            InputSchema = """
            {
              "type": "object",
              "properties": {
                "command": { "type": "string", "description": "status, log, diff, blame" },
                "args": { "type": "string", "description": "Additional arguments" }
              },
              "required": ["command"]
            }
            """,
            OutputSchema = """
            {
              "type": "object",
              "properties": {
                "output": { "type": "string" },
                "exitCode": { "type": "integer" }
              }
            }
            """,
            IsAvailable = true,
            TimeoutSeconds = 60
        });

        _logger.LogInformation("Initialized {Count} default tools", _tools.Count);
    }

    private void RegisterHandlers()
    {
        // MSBuild handler
        _handlers["msbuild"] = async (request, cancellationToken) =>
        {
            var input = JsonDocument.Parse(request.InputJson);
            var projectPath = input.RootElement.GetProperty("projectPath").GetString();
            var configuration = input.RootElement.TryGetProperty("configuration", out var configProp)
                ? configProp.GetString() ?? "Debug"
                : "Debug";

            try
            {
                var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = $"build \"{projectPath}\" -c {configuration}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                if (process == null) throw new InvalidOperationException("Failed to start process");

                await process.WaitForExitAsync(cancellationToken);

                var output = await process.StandardOutput.ReadToEndAsync();
                var errors = await process.StandardError.ReadToEndAsync();

                return new ToolInvocationResult
                {
                    Success = process.ExitCode == 0,
                    OutputJson = JsonSerializer.Serialize(new
                    {
                        exitCode = process.ExitCode,
                        output,
                        errors
                    })
                };
            }
            catch (Exception ex)
            {
                return new ToolInvocationResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        };

        // DotNet Test handler
        _handlers["dotnet-test"] = async (request, cancellationToken) =>
        {
            var input = JsonDocument.Parse(request.InputJson);
            var projectPath = input.RootElement.GetProperty("projectPath").GetString();

            try
            {
                var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = $"test \"{projectPath}\" --logger \"console;verbosity=minimal\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                if (process == null) throw new InvalidOperationException("Failed to start process");

                await process.WaitForExitAsync(cancellationToken);

                var output = await process.StandardOutput.ReadToEndAsync();

                return new ToolInvocationResult
                {
                    Success = process.ExitCode == 0,
                    OutputJson = JsonSerializer.Serialize(new
                    {
                        passed = output.Contains("passed") ? 1 : 0,
                        failed = process.ExitCode == 0 ? 0 : 1,
                        output
                    })
                };
            }
            catch (Exception ex)
            {
                return new ToolInvocationResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        };

        // Static Analysis handler (placeholder - would integrate with real analyzer)
        _handlers["static-analysis"] = async (request, cancellationToken) =>
        {
            // Placeholder implementation
            await Task.Delay(100, cancellationToken);

            return new ToolInvocationResult
            {
                Success = true,
                OutputJson = JsonSerializer.Serialize(new
                {
                    issues = new object[] { },
                    warningCount = 0,
                    errorCount = 0
                })
            };
        };

        // Memory Query handler (placeholder - would integrate with actual memory service)
        _handlers["memory-query"] = async (request, cancellationToken) =>
        {
            // Placeholder implementation
            await Task.Delay(50, cancellationToken);

            return new ToolInvocationResult
            {
                Success = true,
                OutputJson = "[]"  // Empty results for now
            };
        };

        // Git handler (local operations only)
        _handlers["git"] = async (request, cancellationToken) =>
        {
            var input = JsonDocument.Parse(request.InputJson);
            var command = input.RootElement.GetProperty("command").GetString();

            try
            {
                // Only allow safe, local-only git commands
                var allowedCommands = new[] { "status", "log", "diff", "blame" };
                if (!allowedCommands.Contains(command))
                {
                    return new ToolInvocationResult
                    {
                        Success = false,
                        ErrorMessage = $"Command '{command}' not allowed. Only local commands permitted."
                    };
                }

                var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = command,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                if (process == null) throw new InvalidOperationException("Failed to start process");

                await process.WaitForExitAsync(cancellationToken);

                var output = await process.StandardOutput.ReadToEndAsync();
                var errors = await process.StandardError.ReadToEndAsync();

                return new ToolInvocationResult
                {
                    Success = process.ExitCode == 0,
                    OutputJson = JsonSerializer.Serialize(new
                    {
                        output,
                        exitCode = process.ExitCode
                    })
                };
            }
            catch (Exception ex)
            {
                return new ToolInvocationResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        };

        _logger.LogInformation("Registered {Count} tool handlers", _handlers.Count);
    }
}
