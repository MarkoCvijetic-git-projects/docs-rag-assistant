using Azure.Search.Documents.Indexes;
using DocsRag.Application.Ingestion;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// One entry of the <c>chunks-v1</c> index, exactly as stored in Azure AI Search (SPEC §8.1).
/// <para>
/// The attributes are the index schema: <see cref="ChunkIndexSchema"/> builds the index fields from them with
/// <see cref="FieldBuilder"/>. The schema therefore lives in code, is reviewed in PRs, and cannot drift from the class
/// that is uploaded. JSON names are camelCase (see <see cref="ChunkIndexSchema.Serializer"/>).
/// </para>
/// </summary>
public sealed class ChunkSearchDocument
{
    // Simple fields are stored and filterable but not full-text searchable: exact-match values such as IDs.
    [SimpleField(IsKey = true)]
    public required string Id { get; init; }

    [SimpleField(IsFilterable = true)]
    public required string DocumentId { get; init; }

    [SimpleField(IsFilterable = true)]
    public required int Version { get; init; }

    // Every query filters on isActive eq true (SPEC §10.1), so a half-indexed new version is never returned.
    [SimpleField(IsFilterable = true)]
    public required bool IsActive { get; init; }

    // Security trimming (ADR-0002): queries filter allowedGroups/any(g: search.in(g, '<user groups>')).
    [SimpleField(IsFilterable = true)]
    public required IReadOnlyList<string> AllowedGroups { get; init; }

    // Searchable fields take part in keyword (BM25) search, used by hybrid search in M4.
    [SearchableField]
    public required string Title { get; init; }

    [SearchableField]
    public required string HeadingPath { get; init; }

    // English analyzer: stemming ("policies" matches "policy") for the English corpus. Changing the analyzer
    // later requires a new index version, which is the plan anyway when Serbian documents arrive (SPEC §8.1).
    [SearchableField(AnalyzerName = "en.microsoft")]
    public required string Content { get; init; }

    // HNSW vector field: k-NN search over embeddings. Dimensions must equal the embedding model's output
    // (1024, ADR-0005); the service rejects a vector of any other length.
    // IReadOnlyList, not ReadOnlyMemory: FieldBuilder maps only collection types to Collection(Edm.Single),
    // and would treat ReadOnlyMemory as a complex type (a unit test guards this).
    [VectorSearchField(VectorSearchDimensions = ChunkIndexSchema.VectorDimensions, VectorSearchProfileName = ChunkIndexSchema.VectorProfile)]
    public required IReadOnlyList<float> ContentVector { get; init; }

    [SimpleField(IsFilterable = true, IsFacetable = true)]
    public required string SourceType { get; init; }

    // Not filterable or searchable: only returned with results, for citations.
    [SimpleField]
    public int? Page { get; init; }

    [SimpleField(IsSortable = true)]
    public required int Ordinal { get; init; }

    [SimpleField]
    public string? SourceUrl { get; init; }

    [SimpleField(IsFilterable = true)]
    public required string Corpus { get; init; }

    // Tokens in content, stored at ingestion so answer generation can fit sources into the prompt's token budget
    // (SPEC §10.1) without tokenizing every retrieved chunk again.
    [SimpleField]
    public required int TokenCount { get; init; }

    /// <summary>Maps a chunk from the Application layer to the index shape. The only place the two meet.</summary>
    public static ChunkSearchDocument From(IndexedChunk indexed)
    {
        ArgumentNullException.ThrowIfNull(indexed);
        var chunk = indexed.Chunk;

        return new ChunkSearchDocument
        {
            Id = indexed.Id,
            DocumentId = chunk.DocumentId,
            Version = indexed.Version,
            IsActive = indexed.IsActive,
            AllowedGroups = indexed.AllowedGroups,
            Title = chunk.Title,
            HeadingPath = chunk.HeadingPath,
            Content = chunk.Content,
            ContentVector = indexed.Vector.ToArray(),
            // "markdown", "pdf", "docx", the values SPEC §8.1 lists.
            SourceType = chunk.SourceType.ToString().ToLowerInvariant(),
            Page = chunk.Page,
            Ordinal = chunk.Ordinal,
            SourceUrl = chunk.SourceUrl,
            Corpus = indexed.Corpus,
            TokenCount = chunk.TokenCount,
        };
    }
}
