namespace DocsRag.Domain.Documents;

/// <summary>
/// Builds the search-index key of a chunk: <c>{documentId}_{version}_{ordinal}</c> (SPEC §8.1).
/// <para>
/// The key is deterministic: the same document, version and position always give the same key. Indexing the same
/// version twice therefore overwrites the same index entries instead of adding duplicates, which makes ingestion
/// safe to retry (a Service Bus message can be delivered more than once).
/// </para>
/// </summary>
public static class ChunkKey
{
    public static string Create(string documentId, int version, int ordinal)
    {
        ArgumentException.ThrowIfNullOrEmpty(documentId);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);

        // Azure AI Search keys may only contain letters, digits, '_', '-' and '='. '_' is reserved here as the
        // separator, so a document ID with '/' (a file path) or '_' is rejected early with a clear message,
        // instead of failing later as a 400 from the search service. Use DocumentId.FromName for paths.
        if (!documentId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new ArgumentException(
                $"Document ID '{documentId}' may only contain ASCII letters, digits and '-'.", nameof(documentId));
        }

        return $"{documentId}_{version}_{ordinal}";
    }
}
