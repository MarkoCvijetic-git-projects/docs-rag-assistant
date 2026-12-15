namespace DocsRag.Domain.Documents;

/// <summary>
/// One piece of a document that is embedded and indexed on its own: the unit that retrieval returns and answers cite.
/// The fields map to the <c>chunks-v1</c> search index (SPEC §8.1). Version, access groups and the embedding are
/// added at indexing time (#10), because the chunker does not need them.
/// </summary>
public sealed record Chunk
{
    /// <summary>Document the chunk belongs to.</summary>
    public required string DocumentId { get; init; }

    /// <summary>
    /// 0-based position of the chunk in the document. Together with the document ID and version it forms the
    /// deterministic chunk key <c>{documentId}_{version}_{ordinal}</c>, so re-processing overwrites instead of duplicating.
    /// </summary>
    public required int Ordinal { get; init; }

    /// <summary>Document title, repeated on every chunk so a citation can show it without another lookup.</summary>
    public required string Title { get; init; }

    /// <summary>Heading path of the section the chunk starts in, e.g. <c>Leave &gt; Annual leave</c>. Empty if none.</summary>
    public required string HeadingPath { get; init; }

    /// <summary>Plain text of the chunk.</summary>
    public required string Content { get; init; }

    /// <summary>Number of model tokens in <see cref="Content"/>, counted with the embedding model's encoding.</summary>
    public required int TokenCount { get; init; }

    /// <summary>Format of the source document.</summary>
    public required SourceType SourceType { get; init; }

    /// <summary>Original link to the document, if it has one.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Page the chunk starts on, for formats that have pages (PDF).</summary>
    public int? Page { get; init; }
}
