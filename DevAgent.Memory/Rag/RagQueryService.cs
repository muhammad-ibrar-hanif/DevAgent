using Microsoft.Extensions.Logging;

namespace DevAgent.Memory;

/// <summary>
/// Represents a single RAG (Retrieval-Augmented Generation) result.
/// </summary>
public class RagResult
{
    /// <summary>Gets or sets the memory entry ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the memory type.</summary>
    public MemoryType Type { get; set; }

    /// <summary>Gets or sets the memory content.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Gets or sets the reason WHY this memory was recorded.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets the memory creation timestamp.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Gets or sets the relevance score (0-1, higher is more relevant).</summary>
    public float RelevanceScore { get; set; }
}

/// <summary>
/// Service for retrieval-augmented generation (RAG) queries.
/// Uses vector embeddings for semantic search of memory entries.
/// </summary>
public interface IRagQueryService
{
    /// <summary>
    /// Queries memory entries using semantic similarity to the given text.
    /// </summary>
    /// <param name="query">The query text.</param>
    /// <param name="topK">Number of top results to return (default 5).</param>
    /// <param name="memoryType">Optional: filter by specific memory type.</param>
    /// <returns>List of relevant memory entries ranked by relevance score.</returns>
    Task<List<RagResult>> QueryAsync(string query, int topK = 5, MemoryType? memoryType = null);

    /// <summary>
    /// Performs similarity search in the embedding space.
    /// </summary>
    /// <param name="queryEmbedding">The query embedding vector.</param>
    /// <param name="topK">Number of results to return.</param>
    /// <returns>List of most similar memory entries with scores.</returns>
    Task<List<RagResult>> SimilaritySearchAsync(float[] queryEmbedding, int topK = 5);
}

/// <summary>
/// Implementation of IRagQueryService using cosine similarity.
/// </summary>
public class RagQueryService : IRagQueryService
{
    private readonly IMemoryRepository _repository;
    private readonly IEmbeddingService _embeddingService;
    private readonly ILogger<RagQueryService> _logger;

    /// <summary>
    /// Initializes a new instance of RagQueryService.
    /// </summary>
    public RagQueryService(
        IMemoryRepository repository,
        IEmbeddingService embeddingService,
        ILogger<RagQueryService> logger)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _embeddingService = embeddingService ?? throw new ArgumentNullException(nameof(embeddingService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Queries memory using semantic similarity.
    /// </summary>
    public async Task<List<RagResult>> QueryAsync(string query, int topK = 5, MemoryType? memoryType = null)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            _logger.LogWarning("Attempted RAG query with null or empty query");
            return new List<RagResult>();
        }

        try
        {
            // Generate query embedding
            var queryEmbedding = await _embeddingService.GenerateEmbeddingAsync(query);
            if (queryEmbedding == null)
            {
                _logger.LogError("Failed to generate embedding for RAG query");
                return new List<RagResult>();
            }

            _logger.LogDebug("Generated RAG query embedding for text: {Query}", query);

            // Perform similarity search
            var results = await SimilaritySearchAsync(queryEmbedding, topK);

            // Filter by type if specified
            if (memoryType.HasValue)
            {
                results = results
                    .Where(r => r.Type == memoryType.Value)
                    .ToList();

                _logger.LogDebug("RAG query filtered to {Count} results of type {Type}", results.Count, memoryType);
            }

            _logger.LogInformation(
                "RAG query completed: Query='{Query}', Results={Count}, TopK={TopK}",
                query, results.Count, topK);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to execute RAG query: {Query}", query);
            throw;
        }
    }

    /// <summary>
    /// Performs cosine similarity search across all memory embeddings.
    /// </summary>
    public async Task<List<RagResult>> SimilaritySearchAsync(float[] queryEmbedding, int topK = 5)
    {
        if (queryEmbedding == null || queryEmbedding.Length == 0)
        {
            _logger.LogWarning("Similarity search called with null or empty embedding");
            return new List<RagResult>();
        }

        try
        {
            var results = new List<RagResult>();

            // Collect all memory entries from all types
            var allMemories = new List<MemoryEntry>();
            allMemories.AddRange(await _repository.GetByTypeAsync<BusinessDomainMemory>());
            allMemories.AddRange(await _repository.GetByTypeAsync<ApplicationFlowMemory>());
            allMemories.AddRange(await _repository.GetByTypeAsync<DecisionMemory>());
            allMemories.AddRange(await _repository.GetByTypeAsync<FailureMemory>());

            if (allMemories.Count == 0)
            {
                _logger.LogDebug("No memory entries found for similarity search");
                return results;
            }

            // Calculate cosine similarity for each memory
            var similarities = new List<(MemoryEntry memory, float score)>();

            foreach (var memory in allMemories)
            {
                var memoryEmbedding = memory.GetEmbedding();
                if (memoryEmbedding == null || memoryEmbedding.Length != queryEmbedding.Length)
                {
                    continue; // Skip entries without valid embeddings
                }

                var similarity = CosineSimilarity(queryEmbedding, memoryEmbedding);
                similarities.Add((memory, similarity));
            }

            // Sort by relevance and take top K
            var topResults = similarities
                .OrderByDescending(s => s.score)
                .Take(topK)
                .ToList();

            // Convert to RagResult
            results = topResults
                .Select(sr => new RagResult
                {
                    Id = sr.memory.Id,
                    Type = sr.memory.Type,
                    Content = sr.memory.Content,
                    Reason = sr.memory.Reason,
                    CreatedAt = sr.memory.CreatedAt,
                    RelevanceScore = sr.score
                })
                .ToList();

            _logger.LogDebug(
                "Similarity search completed: Total={Total}, TopK={TopK}, MinScore={MinScore:F3}",
                similarities.Count, topResults.Count, topResults.Count > 0 ? topResults.Last().score : 0);

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to execute similarity search");
            throw;
        }
    }

    /// <summary>
    /// Calculates cosine similarity between two vectors.
    /// Returns a value between -1 and 1 (1 = identical direction, 0 = orthogonal).
    /// </summary>
    private float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException("Vectors must have the same length");

        float dotProduct = 0;
        float magnitudeA = 0;
        float magnitudeB = 0;

        for (int i = 0; i < a.Length; i++)
        {
            dotProduct += a[i] * b[i];
            magnitudeA += a[i] * a[i];
            magnitudeB += b[i] * b[i];
        }

        magnitudeA = (float)Math.Sqrt(magnitudeA);
        magnitudeB = (float)Math.Sqrt(magnitudeB);

        if (magnitudeA == 0 || magnitudeB == 0)
            return 0; // One or both vectors are zero

        return dotProduct / (magnitudeA * magnitudeB);
    }
}
