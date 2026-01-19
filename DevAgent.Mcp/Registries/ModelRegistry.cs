using Microsoft.Extensions.Logging;

namespace DevAgent.Mcp;

/// <summary>
/// Manages model selection decisions based on task type and complexity.
/// Implements rules-based model selection for different agent responsibilities.
/// </summary>
public interface IModelRegistry
{
    /// <summary>
    /// Gets all registered models.
    /// </summary>
    /// <returns>List of available models.</returns>
    List<ModelInfo> GetAllModels();

    /// <summary>
    /// Selects the best model for a given task context.
    /// </summary>
    /// <param name="context">The task context influencing selection.</param>
    /// <returns>Selected model or null if no suitable model found.</returns>
    ModelInfo? SelectModel(TaskContext context);

    /// <summary>
    /// Registers a new model in the registry.
    /// </summary>
    void RegisterModel(ModelInfo model);

    /// <summary>
    /// Gets model selection candidates ranked by suitability.
    /// </summary>
    /// <param name="context">The task context.</param>
    /// <returns>Ranked list of candidate models.</returns>
    List<(ModelInfo Model, float Score)> GetModelCandidates(TaskContext context);
}

/// <summary>
/// Implementation of model registry with built-in selection logic.
/// </summary>
public class ModelRegistry : IModelRegistry
{
    private readonly List<ModelInfo> _models = new();
    private readonly ILogger<ModelRegistry> _logger;

    public ModelRegistry(ILogger<ModelRegistry> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        
        // Register default models
        InitializeDefaultModels();
    }

    public List<ModelInfo> GetAllModels() => new(_models);

    public ModelInfo? SelectModel(TaskContext context)
    {
        _logger.LogInformation("Selecting model for agent {AgentType}, complexity {Complexity}",
            context.AgentType, context.Complexity);

        // Get ranked candidates
        var candidates = GetModelCandidates(context);

        if (candidates.Count == 0)
        {
            _logger.LogWarning("No suitable models found for context: {Context}", context.AgentType);
            return null;
        }

        var selected = candidates[0].Model;
        _logger.LogInformation("Selected model {ModelId} with score {Score}",
            selected.ModelId, candidates[0].Score);

        return selected;
    }

    public void RegisterModel(ModelInfo model)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));
        
        // Remove if already exists
        _models.RemoveAll(m => m.ModelId == model.ModelId);
        _models.Add(model);

        _logger.LogInformation("Registered model {ModelId}: {Name}", model.ModelId, model.Name);
    }

    public List<(ModelInfo Model, float Score)> GetModelCandidates(TaskContext context)
    {
        var candidates = new List<(ModelInfo Model, float Score)>();

        foreach (var model in _models)
        {
            if (!model.IsAvailable)
            {
                continue;
            }

            var score = CalculateModelScore(model, context);
            if (score > 0)
            {
                candidates.Add((model, score));
            }
        }

        // Sort by score descending
        candidates = candidates.OrderByDescending(c => c.Score).ToList();

        return candidates;
    }

    private float CalculateModelScore(ModelInfo model, TaskContext context)
    {
        float score = 0f;

        // Base score
        score += 50f;

        // Model purpose match
        if (model.Purpose == context.AgentType.ToLower())
        {
            score += 30f;
        }

        // Context window suitability
        if (context.Complexity == "high" && model.ContextWindowTokens >= 32768)
        {
            score += 20f;
        }
        else if (context.Complexity == "medium" && model.ContextWindowTokens >= 16384)
        {
            score += 15f;
        }
        else if (context.Complexity == "low" && model.ContextWindowTokens >= 8192)
        {
            score += 10f;
        }

        // Tool use requirement
        if (context.RequiredCapabilities.Contains("tool-use") && model.SupportsToolUse)
        {
            score += 10f;
        }

        // Penalty for prior failures with this model
        if (context.PriorFailures.Contains(model.ModelId))
        {
            score -= 25f;
        }

        return Math.Max(0f, score);
    }

    private void InitializeDefaultModels()
    {
        // Register the Qwen 2.5 Coder model (main model)
        RegisterModel(new ModelInfo
        {
            ModelId = "qwen2.5-coder-14b",
            Name = "Qwen 2.5 Coder 14B",
            Purpose = "code-generation",
            ContextWindowTokens = 32768,
            RecommendedTemperature = 0.5f,
            RecommendedMaxTokens = 4096,
            SupportsToolUse = true,
            IsAvailable = true,
            EndpointUrl = "http://localhost:1234/v1"
        });

        // Register reasoning variant (same model, different parameters)
        RegisterModel(new ModelInfo
        {
            ModelId = "qwen2.5-coder-14b-reasoning",
            Name = "Qwen 2.5 Coder 14B (Reasoning Mode)",
            Purpose = "debugging",
            ContextWindowTokens = 32768,
            RecommendedTemperature = 0.3f,  // Lower temperature for more focused reasoning
            RecommendedMaxTokens = 4096,
            SupportsToolUse = true,
            IsAvailable = true,
            EndpointUrl = "http://localhost:1234/v1"
        });

        // Register analysis variant
        RegisterModel(new ModelInfo
        {
            ModelId = "qwen2.5-coder-14b-analysis",
            Name = "Qwen 2.5 Coder 14B (Analysis Mode)",
            Purpose = "review",
            ContextWindowTokens = 32768,
            RecommendedTemperature = 0.2f,  // Even lower for detailed analysis
            RecommendedMaxTokens = 2048,
            SupportsToolUse = true,
            IsAvailable = true,
            EndpointUrl = "http://localhost:1234/v1"
        });

        _logger.LogInformation("Initialized {Count} default models", _models.Count);
    }
}

/// <summary>
/// Model selection rules engine that makes decisions based on agent type and task complexity.
/// </summary>
public class ModelSelectionEngine
{
    private readonly IModelRegistry _registry;
    private readonly ILogger<ModelSelectionEngine> _logger;

    public ModelSelectionEngine(IModelRegistry registry, ILogger<ModelSelectionEngine> logger)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Selects a model and returns the decision with reasoning.
    /// </summary>
    public ModelDecision SelectModelWithReasoning(TaskContext context)
    {
        var model = _registry.SelectModel(context);

        var decision = new ModelDecision
        {
            TaskId = context.TaskId,
            AgentName = context.AgentType,
            ModelSelected = model?.ModelId ?? "fallback",
            TaskComplexity = context.Complexity,
            Timestamp = DateTime.UtcNow
        };

        if (model != null)
        {
            decision.Reason = GenerateSelectionReason(model, context);
            _logger.LogInformation("Model selected: {ModelId} for {AgentType}. Reason: {Reason}",
                model.ModelId, context.AgentType, decision.Reason);
        }
        else
        {
            decision.Reason = "No suitable model found; using fallback configuration";
            _logger.LogWarning("No suitable model found for {AgentType}", context.AgentType);
        }

        return decision;
    }

    private string GenerateSelectionReason(ModelInfo model, TaskContext context)
    {
        var reasons = new List<string>();

        // Add matching criteria
        if (model.Purpose == context.AgentType.ToLower())
        {
            reasons.Add($"purpose matches {context.AgentType}");
        }

        if (context.Complexity == "high" && model.ContextWindowTokens >= 32768)
        {
            reasons.Add("large context window suitable for high complexity");
        }

        if (model.SupportsToolUse && context.RequiredCapabilities.Contains("tool-use"))
        {
            reasons.Add("supports required tool-use capability");
        }

        return string.Join("; ", reasons.Any() ? reasons : new List<string> { "default selection" });
    }
}
