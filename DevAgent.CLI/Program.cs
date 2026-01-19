using DevAgent.Memory;
using DevAgent.Mcp;
using DevAgent.Orchestrator;
using DevAgent.Shared.Configuration;
using DevAgent.Shared.Llm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

// 1. Create a service collection
var services = new ServiceCollection();

// 2. Add logging
services.AddLogging(builder => builder.AddConsole());

// 3. Register configuration
var llmOptions = new LlmOptions();
services.AddSingleton(llmOptions);

// 4. Register Memory (persistence layer)
var connectionString = @"Server=.\SQLEXPRESS;Database=DevAgentDB;Trusted_Connection=True;";
services.AddDbContext<MemoryDbContext>(options =>
    options.UseSqlServer(connectionString));
services.AddScoped<IMemoryService, MemoryService>();

// 5. Register Mcp (model/tool selection)
services.AddScoped<IMcpService, McpService>();

// 6. Register Semantic Kernel
var kernelBuilder = Kernel.CreateBuilder();
kernelBuilder.AddOpenAIChatCompletion(
    modelId: llmOptions.ChatModel,
    apiKey: "local",
    httpClient: new HttpClient
    {
        BaseAddress = new Uri(llmOptions.BaseUrl)
    });

var kernel = kernelBuilder.Build();
services.AddSingleton(kernel);

// 7. Register Orchestrator (coordinator)  
// Create IOrchestrator factory to avoid namespace collision
services.AddScoped<IOrchestrator>(serviceProvider => 
    new DevAgent.Orchestrator.Orchestrator(
        serviceProvider.GetRequiredService<IMemoryService>(),
        serviceProvider.GetRequiredService<IMcpService>(),
        serviceProvider.GetRequiredService<ILogger<DevAgent.Orchestrator.Orchestrator>>()));

// 8. Build the service provider
var provider = services.BuildServiceProvider();

// 9. Resolve and use Orchestrator
var orchestrator = provider.GetRequiredService<IOrchestrator>();
var llmClient = provider.GetRequiredService<ILlmClient>();

// 10. Perform health check to verify LM Studio connectivity
Console.WriteLine("\n=== PHASE 1: Local LLM Connectivity Health Check ===\n");
var healthCheck = await llmClient.HealthCheckAsync();

Console.WriteLine($"Base URL: {healthCheck.BaseUrl}");
Console.WriteLine($"Status: {(healthCheck.IsHealthy ? "✓ Connected" : "✗ Failed")}");
Console.WriteLine($"Response Time: {healthCheck.ResponseTime.TotalMilliseconds:F2}ms");

if (healthCheck.IsHealthy && healthCheck.AvailableModels.Count > 0)
{
    Console.WriteLine($"Available Models ({healthCheck.AvailableModels.Count}):");
    foreach (var model in healthCheck.AvailableModels)
    {
        Console.WriteLine($"  • {model}");
    }
}
else if (!healthCheck.IsHealthy)
{
    Console.WriteLine($"Error: {healthCheck.ErrorMessage}");
}

Console.WriteLine("\n=== DevAgent Orchestrator Initialized ===\n");
await orchestrator.ResumeTaskAsync("sample-task-id");
