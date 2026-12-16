namespace DocsRag.Application.Retrieval;

/// <summary>
/// Retrieval strategies (SPEC §10.1). Selected by configuration, so evals can run the same questions through
/// different strategies and compare the numbers.
/// </summary>
public enum RetrievalStrategy
{
    /// <summary>k-nearest-neighbour search on the chunk embeddings only. The M1 baseline.</summary>
    Vector,

    // M4: Hybrid (BM25 + vector, fused with RRF) and HybridSemantic (hybrid, reranked by the semantic ranker).
}

/// <summary>Retrieval settings.</summary>
public sealed class RetrievalOptions
{
    public RetrievalStrategy Strategy { get; init; } = RetrievalStrategy.Vector;
}
