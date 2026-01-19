using Microsoft.Extensions.DependencyInjection;

namespace DevAgent.Build;

/// <summary>
/// Extension methods for registering Build services in the dependency injection container.
/// </summary>
public static class BuildServiceCollectionExtensions
{
    /// <summary>
    /// Adds build agents and services to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddBuildServices(this IServiceCollection services)
    {
        if (services == null) throw new ArgumentNullException(nameof(services));

        // Register build/test agents
        services.AddScoped<IBuildAgent, BuildAgent>();
        services.AddScoped<ITestAgent, TestAgent>();

        // Register analysis services
        services.AddScoped<IFailureAnalyzer, FailureAnalyzer>();

        // Register review agents and services
        services.AddScoped<IReviewAgent, ReviewAgent>();
        services.AddScoped<IQualityGateEvaluator, QualityGateEvaluator>();
        services.AddScoped<IReviewCommentGenerator, ReviewCommentGenerator>();
        services.AddScoped<IAutoFixEngine, AutoFixEngine>();

        return services;
    }
}
