using DocsRag.Domain.Documents;

namespace DocsRag.Application.Ingestion;

/// <summary>
/// Port for writing chunks to the search index (Azure AI Search, ADR-0001). Ingestion writes and cleans up;
/// searching goes through <c>IRetriever</c> (#11), so each side depends only on what it uses.
/// </summary>
public interface IChunkIndex
{
    /// <summary>Creates the index if it does not exist, or updates it to the schema in code. Safe to call every time.</summary>
    Task EnsureCreatedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes chunks, replacing any entry with the same key. Because keys are deterministic (<see cref="ChunkKey"/>),
    /// writing the same chunks twice gives the same index as writing them once.
    /// </summary>
    Task UpsertAsync(IReadOnlyList<IndexedChunk> chunks, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keys of the chunks of a document, up to and including a version. A chunk written in the last seconds may be missing,
    /// because Azure AI Search makes new entries searchable with a short delay. Add the keys that are known.
    /// </summary>
    Task<IReadOnlyList<string>> FindKeysAsync(string documentId, int maxVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes chunks and makes others active, in this order, so a search never finds both. Deleting a key that is gone is
    /// fine; activating one that is gone is an error.
    /// </summary>
    Task SwitchAsync(IReadOnlyCollection<string> activate, IReadOnlyCollection<string> delete, CancellationToken cancellationToken = default);
}

/// <summary>
/// A chunk with everything the index stores besides its text: version, access groups, corpus and embedding.
/// </summary>
/// <param name="Chunk">Text and position from the chunker.</param>
/// <param name="Version">Document version, from 1 (FR-3).</param>
/// <param name="IsActive">Whether retrieval may return it. Only the active version of a document is (SPEC §9.4).</param>
/// <param name="AllowedGroups">Entra group object IDs that may see the chunk, or <see cref="AccessGroups.Everyone"/>.</param>
/// <param name="Corpus"><c>msdocs</c> or <c>company</c>, so evals can report each corpus separately.</param>
/// <param name="Vector">Embedding of the chunk's embedding text.</param>
public sealed record IndexedChunk(
    Chunk Chunk,
    int Version,
    bool IsActive,
    IReadOnlyList<string> AllowedGroups,
    string Corpus,
    ReadOnlyMemory<float> Vector)
{
    /// <summary>Search-index key, <c>{documentId}_{version}_{ordinal}</c>.</summary>
    public string Id => ChunkKey.Create(Chunk.DocumentId, Version, Chunk.Ordinal);
}
