using DocsRag.Domain.Documents;
using Microsoft.Extensions.AI;

namespace DocsRag.Application.Ingestion;

/// <summary>What to ingest: the document's identity and who may see it. The file content is passed separately.</summary>
/// <param name="DocumentId">Document ID (a GUID, see <see cref="DocumentId"/>).</param>
/// <param name="Version">Document version, from 1.</param>
/// <param name="FileName">Original file name, the title of last resort.</param>
/// <param name="SourceType">File format, which selects the parser.</param>
/// <param name="AllowedGroups">Entra group object IDs, or <see cref="AccessGroups.Everyone"/>.</param>
/// <param name="Corpus"><c>msdocs</c> or <c>company</c>.</param>
/// <param name="IsActive">Whether retrieval may return the chunks (SPEC §9.4).</param>
public sealed record IngestDocumentCommand(
    string DocumentId,
    int Version,
    string FileName,
    SourceType SourceType,
    IReadOnlyList<string> AllowedGroups,
    string Corpus,
    bool IsActive = true);

/// <summary>Outcome of ingesting one document, stored on the document version (SPEC §8.2).</summary>
/// <param name="ChunkCount">Chunks written to the index.</param>
/// <param name="EmbeddingTokens">Tokens billed for embeddings, if the model reported them (for cost, NFR-5).</param>
public sealed record IngestionResult(int ChunkCount, long? EmbeddingTokens);

/// <summary>Settings of the embedding step.</summary>
public sealed class IngestionOptions
{
    /// <summary>
    /// Vector length. text-embedding-3-large is shortened from 3072 to 1024 dimensions (ADR-0005): a third of the
    /// index size for a small loss in quality. Must match the index's vector field, so it is fixed per index version.
    /// </summary>
    public int EmbeddingDimensions { get; init; } = 1024;

    /// <summary>
    /// Chunks per embedding call (SPEC §9.3). One call per chunk would multiply latency and the chance of hitting
    /// the rate limit; one call for a whole document could exceed the request size limit. 16 is between the two.
    /// </summary>
    public int EmbeddingBatchSize { get; init; } = 16;
}

/// <summary>
/// Ingestion use case for one document: parse → chunk → embed → index (SPEC §5.2).
/// <para>
/// It depends only on ports (<see cref="IDocumentParser"/>, <see cref="IChunker"/>, <see cref="IChunkIndex"/>) and on
/// <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/> from Microsoft.Extensions.AI, never on an Azure SDK. The same
/// code runs in the local script now and in the Azure Function later (M3), and unit tests run it with fakes.
/// </para>
/// </summary>
public sealed class DocumentIngestor
{
    private readonly Dictionary<SourceType, IDocumentParser> _parsers;
    private readonly IChunker _chunker;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings;
    private readonly IChunkIndex _index;
    private readonly IngestionOptions _options;

    public DocumentIngestor(
        IEnumerable<IDocumentParser> parsers,
        IChunker chunker,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        IChunkIndex index,
        IngestionOptions options)
    {
        ArgumentNullException.ThrowIfNull(parsers);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.EmbeddingBatchSize, 1, nameof(options.EmbeddingBatchSize));

        // One parser per format; ToDictionary throws if two parsers claim the same format, a wiring mistake.
        _parsers = parsers.ToDictionary(p => p.SourceType);
        _chunker = chunker ?? throw new ArgumentNullException(nameof(chunker));
        _embeddings = embeddings ?? throw new ArgumentNullException(nameof(embeddings));
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _options = options;
    }

    /// <summary>
    /// The text that is embedded for a chunk: <c>"{title} &gt; {headingPath}\n\n{content}"</c> (SPEC §9.3).
    /// The title and heading path give the vector context that the chunk text alone may not have: a chunk that
    /// says "keep it under 30 days" is only findable for "log retention" if the heading says what "it" is.
    /// </summary>
    public static string EmbeddingText(Chunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        var context = chunk.HeadingPath.Length == 0
            ? chunk.Title
            : chunk.Title + DocumentSection.HeadingSeparator + chunk.HeadingPath;

        return context + "\n\n" + chunk.Content;
    }

    public async Task<IngestionResult> IngestAsync(
        IngestDocumentCommand command,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(content);

        if (!_parsers.TryGetValue(command.SourceType, out var parser))
        {
            throw new NotSupportedException($"No parser is registered for {command.SourceType} documents.");
        }

        // 1. Parse and chunk: pure CPU work, no network.
        var document = await parser.ParseAsync(content, command.FileName, cancellationToken);
        var chunks = _chunker.Split(command.DocumentId, document);

        // 2. Embed in batches. The model's usage report gives the tokens billed, which go into the cost figures.
        var embeddingOptions = new EmbeddingGenerationOptions { Dimensions = _options.EmbeddingDimensions };
        var indexed = new List<IndexedChunk>(chunks.Count);
        long? tokens = null;

        foreach (var batch in chunks.Chunk(_options.EmbeddingBatchSize))
        {
            var embeddings = await _embeddings.GenerateAsync(
                batch.Select(EmbeddingText), embeddingOptions, cancellationToken);

            // The API returns one embedding per input, in input order. A different count would pair chunks with
            // the wrong vectors, which retrieval could never detect, so it fails here instead.
            if (embeddings.Count != batch.Length)
            {
                throw new InvalidOperationException(
                    $"Expected {batch.Length} embeddings, got {embeddings.Count}.");
            }

            if (embeddings.Usage?.InputTokenCount is { } used)
            {
                tokens = (tokens ?? 0) + used;
            }

            indexed.AddRange(batch.Select((chunk, i) => new IndexedChunk(
                chunk,
                command.Version,
                command.IsActive,
                command.AllowedGroups,
                command.Corpus,
                embeddings[i].Vector)));
        }

        // 3. Write everything once all embeddings exist, so a failed embedding call leaves no half-indexed document.
        await _index.UpsertAsync(indexed, cancellationToken);

        return new IngestionResult(indexed.Count, tokens);
    }
}
