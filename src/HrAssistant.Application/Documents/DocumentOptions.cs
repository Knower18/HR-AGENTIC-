namespace HrAssistant.Application.Documents;

/// <summary>Bound from the "Rag" configuration section.</summary>
public class RagOptions
{
    public const string SectionName = "Rag";

    /// <summary>Number of chunks handed to the LLM per question (after the per-document cap).</summary>
    public int TopK { get; set; } = 10;

    /// <summary>Candidates fetched from the vector store before diversity filtering (≥ TopK).</summary>
    public int CandidateCount { get; set; } = 20;

    /// <summary>
    /// Max chunks per document in the evidence set. Stops one long document from crowding out another that
    /// states a different rule, so conflicts between policies are surfaced instead of hidden.
    /// </summary>
    public int MaxChunksPerDocument { get; set; } = 4;

    /// <summary>Cosine-similarity floor; weaker hits are discarded before the LLM sees them.</summary>
    public double MinScore { get; set; } = 0.25;

    /// <summary>Target chunk length in characters.</summary>
    public int ChunkSize { get; set; } = 1200;

    /// <summary>Characters repeated from the end of one chunk at the start of the next.</summary>
    public int ChunkOverlap { get; set; } = 200;

    /// <summary>Embeddings are requested in batches of this many texts.</summary>
    public int EmbeddingBatchSize { get; set; } = 64;
}

/// <summary>Bound from the "Storage" configuration section.</summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    public string Root { get; set; } = "storage";
    public int MaxUploadMb { get; set; } = 20;
}
