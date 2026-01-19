namespace DevAgent.Memory;

/// <summary>
/// Represents different memory types in the DevAgent system.
/// </summary>
public enum MemoryType
{
    BusinessDomain,
    ApplicationFlow,
    Decision,
    Failure
}

/// <summary>
/// Base memory entity with embedding support for RAG retrieval.
/// Append-only: once created, entries cannot be modified.
/// </summary>
public abstract class MemoryEntry
{
    /// <summary>Gets or sets the unique memory identifier (GUID).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Gets or sets the memory type category.</summary>
    public MemoryType Type { get; set; }

    /// <summary>Gets or sets the memory content (text or JSON).</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Gets or sets the reason WHY this memory was recorded (critical for reasoning).</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional reference ID to link related memories.</summary>
    public string? ReferenceId { get; set; }

    /// <summary>Gets or sets the vector embedding (384-dimensional for Qwen embeddings).</summary>
    public byte[]? EmbeddingBytes { get; set; }

    /// <summary>Gets or sets the embedding dimensions (default 384 for Qwen).</summary>
    public int EmbeddingDimensions { get; set; } = 384;

    /// <summary>Gets or sets the creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Helper method to set embedding from float array and serialize to bytes.</summary>
    public void SetEmbedding(float[]? embedding)
    {
        if (embedding == null)
        {
            EmbeddingBytes = null;
            EmbeddingDimensions = 0;
            return;
        }

        EmbeddingDimensions = embedding.Length;
        EmbeddingBytes = new byte[embedding.Length * sizeof(float)];
        Buffer.BlockCopy(embedding, 0, EmbeddingBytes, 0, EmbeddingBytes.Length);
    }

    /// <summary>Helper method to get embedding as float array from serialized bytes.</summary>
    public float[]? GetEmbedding()
    {
        if (EmbeddingBytes == null || EmbeddingDimensions == 0)
            return null;

        var embedding = new float[EmbeddingDimensions];
        Buffer.BlockCopy(EmbeddingBytes, 0, embedding, 0, EmbeddingBytes.Length);
        return embedding;
    }
}

/// <summary>
/// Business domain memory (e.g., requirements, constraints, API contracts).
/// </summary>
public class BusinessDomainMemory : MemoryEntry
{
    /// <summary>Initializes a new instance of BusinessDomainMemory.</summary>
    public BusinessDomainMemory()
    {
        Type = MemoryType.BusinessDomain;
    }
}

/// <summary>
/// Application flow memory (e.g., execution paths, state transitions).
/// </summary>
public class ApplicationFlowMemory : MemoryEntry
{
    /// <summary>Initializes a new instance of ApplicationFlowMemory.</summary>
    public ApplicationFlowMemory()
    {
        Type = MemoryType.ApplicationFlow;
    }
}

/// <summary>
/// Decision memory (e.g., why a design choice was made).
/// </summary>
public class DecisionMemory : MemoryEntry
{
    /// <summary>Initializes a new instance of DecisionMemory.</summary>
    public DecisionMemory()
    {
        Type = MemoryType.Decision;
    }
}

/// <summary>
/// Failure memory (e.g., errors encountered and resolution).
/// </summary>
public class FailureMemory : MemoryEntry
{
    /// <summary>Gets or sets the stack trace of the failure (optional).</summary>
    public string? StackTrace { get; set; }

    /// <summary>Gets or sets the resolution applied for this failure (optional).</summary>
    public string? Resolution { get; set; }

    /// <summary>Initializes a new instance of FailureMemory.</summary>
    public FailureMemory()
    {
        Type = MemoryType.Failure;
    }
}
