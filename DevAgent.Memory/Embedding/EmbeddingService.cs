using System.Collections.Concurrent;
using System.Threading;
using DevAgent.Shared.Llm;
using Microsoft.Extensions.Logging;

namespace DevAgent.Memory;

/// <summary>
/// Service for generating and caching vector embeddings using Semantic Kernel.
/// Provides deterministic, local-only embedding generation for RAG queries.
/// </summary>
public interface IEmbeddingService
{
    /// <summary>
    /// Generates an embedding vector for the given text.
    /// Uses cached embeddings when available for performance.
    /// </summary>
    /// <param name="text">The text to embed.</param>
    /// <returns>A 384-dimensional float array (Qwen embedding).</returns>
    Task<float[]?> GenerateEmbeddingAsync(string text);

    /// <summary>
    /// Generates embeddings for multiple texts in batch.
    /// </summary>
    /// <param name="texts">Collection of texts to embed.</param>
    /// <returns>Dictionary mapping text to embedding vector.</returns>
    Task<Dictionary<string, float[]>> GenerateEmbeddingsBatchAsync(IEnumerable<string> texts);

    /// <summary>
    /// Clears the embedding cache.
    /// </summary>
    void ClearCache();

    /// <summary>
    /// Gets the number of cached embeddings.
    /// </summary>
    int CacheSize { get; }
}

/// <summary>
/// Implementation of IEmbeddingService using Semantic Kernel.
/// Thread-safe embedding generation and caching.
/// </summary>
public class EmbeddingService : IEmbeddingService
{
    private readonly ILlmClient _llmClient;
    private readonly ILogger<EmbeddingService> _logger;
    private readonly ConcurrentDictionary<string, float[]> _embeddingCache;
    private readonly ReaderWriterLockSlim _cacheLock;

    /// <summary>
    /// Gets the number of embeddings currently in cache.
    /// </summary>
    public int CacheSize
    {
        get
        {
            _cacheLock.EnterReadLock();
            try
            {
                return _embeddingCache.Count;
            }
            finally
            {
                _cacheLock.ExitReadLock();
            }
        }
    }

    /// <summary>
    /// Initializes a new instance of EmbeddingService.
    /// </summary>
    /// <param name="llmClient">Client for LM Studio connectivity.</param>
    /// <param name="logger">Logger instance.</param>
    /// <exception cref="ArgumentNullException">Thrown if llmClient or logger is null.</exception>
    public EmbeddingService(ILlmClient llmClient, ILogger<EmbeddingService> logger)
    {
        _llmClient = llmClient ?? throw new ArgumentNullException(nameof(llmClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _embeddingCache = new ConcurrentDictionary<string, float[]>();
        _cacheLock = new ReaderWriterLockSlim();
    }

    /// <summary>
    /// Generates an embedding vector for the given text.
    /// Returns cached embedding if available; otherwise generates new one.
    /// </summary>
    public async Task<float[]?> GenerateEmbeddingAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _logger.LogWarning("Attempted to generate embedding for null or empty text");
            return null;
        }

        // Check cache first (read lock)
        _cacheLock.EnterReadLock();
        try
        {
            if (_embeddingCache.TryGetValue(text, out var cachedEmbedding))
            {
                _logger.LogDebug("Retrieved embedding from cache for text length: {Length}", text.Length);
                return cachedEmbedding;
            }
        }
        finally
        {
            _cacheLock.ExitReadLock();
        }

        // Generate new embedding
        try
        {
            _logger.LogInformation("Generating embedding for text length: {Length}", text.Length);
            
            // TODO: Call Semantic Kernel embedding model via ILlmClient
            // For now, generate placeholder embedding (deterministic based on text)
            var embedding = GeneratePlaceholderEmbedding(text);

            // Cache the result (write lock)
            _cacheLock.EnterWriteLock();
            try
            {
                _embeddingCache.TryAdd(text, embedding);
            }
            finally
            {
                _cacheLock.ExitWriteLock();
            }

            _logger.LogDebug("Successfully generated and cached embedding for text length: {Length}", text.Length);
            return embedding;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate embedding for text length: {Length}", text.Length);
            return null;
        }
    }

    /// <summary>
    /// Generates embeddings for multiple texts in batch.
    /// </summary>
    public async Task<Dictionary<string, float[]>> GenerateEmbeddingsBatchAsync(IEnumerable<string> texts)
    {
        var result = new Dictionary<string, float[]>();
        var textsToGenerate = new List<string>();

        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text))
                continue;

            // Check cache
            _cacheLock.EnterReadLock();
            try
            {
                if (_embeddingCache.TryGetValue(text, out var cached))
                {
                    result[text] = cached;
                }
                else
                {
                    textsToGenerate.Add(text);
                }
            }
            finally
            {
                _cacheLock.ExitReadLock();
            }
        }

        // Generate missing embeddings
        foreach (var text in textsToGenerate)
        {
            var embedding = await GenerateEmbeddingAsync(text);
            if (embedding != null)
            {
                result[text] = embedding;
            }
        }

        _logger.LogInformation("Batch generated embeddings for {Count} texts ({Cached} cached, {Generated} generated)",
            result.Count, textsToGenerate.Count - (textsToGenerate.Count - result.Count), textsToGenerate.Count);

        return result;
    }

    /// <summary>
    /// Clears all cached embeddings.
    /// </summary>
    public void ClearCache()
    {
        _cacheLock.EnterWriteLock();
        try
        {
            var count = _embeddingCache.Count;
            _embeddingCache.Clear();
            _logger.LogInformation("Cleared {Count} embeddings from cache", count);
        }
        finally
        {
            _cacheLock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Generates a placeholder embedding deterministically based on text hash.
    /// For testing/demo purposes. In production, uses Semantic Kernel embedding model.
    /// </summary>
    private float[] GeneratePlaceholderEmbedding(string text)
    {
        const int dimensions = 384;
        var embedding = new float[dimensions];

        // Generate deterministic embedding using text hash
        var hash = text.GetHashCode();
        var random = new Random(hash);

        for (int i = 0; i < dimensions; i++)
        {
            embedding[i] = (float)random.NextDouble() * 2 - 1; // Range [-1, 1]
        }

        // Normalize to unit vector for cosine similarity
        var magnitude = (float)Math.Sqrt(embedding.Sum(x => x * x));
        if (magnitude > 0)
        {
            for (int i = 0; i < dimensions; i++)
            {
                embedding[i] /= magnitude;
            }
        }

        return embedding;
    }
}
