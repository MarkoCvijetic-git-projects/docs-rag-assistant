namespace DocsRag.Infrastructure.Chunking;

/// <summary>
/// Settings of the <c>fixed</c> chunking strategy (SPEC §9.2). Defaults are the M1 baseline: 512 tokens with 64 overlap.
/// </summary>
public sealed class FixedSizeChunkerOptions
{
    /// <summary>
    /// Largest chunk in model tokens. Small enough that 5 chunks fit the ~6k-token source budget of the prompt
    /// (SPEC §10.1) with room to spare, large enough that a chunk usually holds a complete thought.
    /// </summary>
    public int MaxTokens { get; init; } = 512;

    /// <summary>
    /// Tokens repeated at the start of the next chunk (here 12.5%). A sentence cut at a chunk boundary
    /// then appears whole in at least one chunk, so a fact on the boundary can still be retrieved.
    /// </summary>
    public int OverlapTokens { get; init; } = 64;
}
