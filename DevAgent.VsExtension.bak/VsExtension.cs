using DevAgent.Orchestrator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.Extensibility;

namespace DevAgent.VsExtension;

/// <summary>
/// Visual Studio extension implementation.
/// Provides IDE integration for DevAgent orchestrator.
/// </summary>
public class VsExtension : Extension, IVsExtension
{
    private readonly IOrchestrator _orchestrator;
    private readonly ILogger<VsExtension> _logger;

    public VsExtension(IOrchestrator orchestrator, ILogger<VsExtension> logger)
    {
        _orchestrator = orchestrator;
        _logger = logger;
    }

    public override ExtensionConfiguration ExtensionConfiguration => new()
    {
        Metadata = new("DevAgent", new Version(1, 0, 0), "DevAgent", "Multi-Agent Orchestration for Visual Studio", "Dev Agent IDE Integration")
    };

    public async Task InitializeAsync()
    {
        _logger.LogInformation("Initializing DevAgent Visual Studio extension");
        await Task.CompletedTask;
    }

    public async Task<string> GetExtensionVersionAsync()
    {
        return await Task.FromResult("1.0.0-alpha");
    }
}
