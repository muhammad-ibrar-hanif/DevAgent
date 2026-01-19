using Microsoft.Extensions.DependencyInjection;

namespace DevAgent.Mcp;

/// <summary>
/// Extension methods for registering MCP services in the dependency injection container.
/// </summary>
public static class McpServiceCollectionExtensions
{
    /// <summary>
    /// Adds MCP services to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddMcpServices(this IServiceCollection services)
    {
        if (services == null) throw new ArgumentNullException(nameof(services));

        // Register registries
        services.AddSingleton<IModelRegistry, ModelRegistry>();
        services.AddSingleton<IToolRegistry, ToolRegistry>();

        // Register MCP service
        services.AddScoped<IMcpService, McpService>();

        // Register orchestrator integration
        services.AddScoped<IMcpOrchestratorIntegration, McpOrchestratorIntegration>();

        return services;
    }

    /// <summary>
    /// Adds MCP services with custom model registry implementation.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureRegistry">Action to configure the model registry.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddMcpServices(
        this IServiceCollection services,
        Action<IModelRegistry> configureRegistry)
    {
        if (services == null) throw new ArgumentNullException(nameof(services));

        // Register registries
        services.AddSingleton<IModelRegistry>(provider =>
        {
            var registry = new ModelRegistry(provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ModelRegistry>>());
            configureRegistry(registry);
            return registry;
        });

        services.AddSingleton<IToolRegistry, ToolRegistry>();

        // Register MCP service
        services.AddScoped<IMcpService, McpService>();

        // Register orchestrator integration
        services.AddScoped<IMcpOrchestratorIntegration, McpOrchestratorIntegration>();

        return services;
    }
}
