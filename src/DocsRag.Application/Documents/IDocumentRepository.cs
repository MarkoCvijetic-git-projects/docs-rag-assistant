using DocsRag.Domain.Documents;

namespace DocsRag.Application.Documents;

/// <summary>A document and the ETag it was read with. Saving with that ETag fails if someone changed it in between.</summary>
public sealed record StoredDocument(Document Document, string ETag);

/// <summary>One page of a list. Pass the continuation token back to get the next page; it is null on the last one.</summary>
public sealed record DocumentPage(IReadOnlyList<Document> Items, string? ContinuationToken);

/// <summary>Port for document metadata (Cosmos DB, ADR-0004).</summary>
public interface IDocumentRepository
{
    Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Documents shared with everyone or with one of the groups, newest first.</summary>
    /// <exception cref="InvalidContinuationTokenException">The token isn't one this repository gave out.</exception>
    Task<DocumentPage> ListAsync(
        IReadOnlyList<string> userGroups,
        DocumentStatus? status,
        int limit,
        string? continuationToken,
        CancellationToken cancellationToken = default);

    /// <summary>Every document, regardless of its groups. Only for background and admin work, never for a user's list.</summary>
    IAsyncEnumerable<Document> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates the document when <paramref name="etag"/> is null, otherwise replaces the version that was read.</summary>
    /// <exception cref="DocumentConflictException">The document changed since it was read, or already exists.</exception>
    Task SaveAsync(Document document, string? etag, CancellationToken cancellationToken = default);

    /// <exception cref="DocumentConflictException">The document changed since it was read.</exception>
    Task DeleteAsync(string id, string etag, CancellationToken cancellationToken = default);
}

/// <summary>Port for the original files (Blob Storage).</summary>
public interface IDocumentFileStore
{
    Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Deletes the files of every version. Does nothing when there are none, so it is safe to repeat.</summary>
    Task DeleteAllAsync(string documentId, CancellationToken cancellationToken = default);
}

public sealed class DocumentConflictException(string documentId, Exception? innerException = null)
    : Exception($"Document '{documentId}' was changed by another request.", innerException);

public sealed class InvalidContinuationTokenException(Exception? innerException = null)
    : Exception("The continuation token is not valid.", innerException);
