namespace DocsRag.Domain.Documents;

/// <summary>Where a document version is in processing (state diagram in SPEC §8.2).</summary>
public enum DocumentStatus
{
    Pending,
    Processing,
    Indexed,
    Failed,

    /// <summary>The owner deleted the document. The worker removes its chunks, files and metadata.</summary>
    Deleting,
}

/// <summary>One uploaded file of a document. A new upload adds a version and never changes an earlier one.</summary>
public sealed record DocumentVersion(
    int Version,
    string FileName,
    string BlobPath,
    string ContentType,
    SourceType SourceType,
    long SizeBytes,
    string ContentHash,
    DocumentStatus Status,
    DateTimeOffset UploadedAt)
{
    /// <summary>Why processing failed; also why the last attempt failed while it is still retried.</summary>
    public string? Error { get; init; }

    public int? ChunkCount { get; init; }

    public long? EmbeddingTokens { get; init; }
}

/// <summary>Metadata of an uploaded document (SPEC §8.2). Its text lives in the search index, the original file in Blob Storage.</summary>
public sealed record Document(
    string Id,
    string Title,
    string OwnerUserId,
    IReadOnlyList<string> AllowedGroups,
    IReadOnlyList<DocumentVersion> Versions,
    DateTimeOffset CreatedAt)
{
    /// <summary>The version that answers come from; null until the first one is indexed.</summary>
    public int? ActiveVersion { get; init; }

    public DocumentVersion Latest => Versions[^1];

    public bool IsDeleting => Latest.Status == DocumentStatus.Deleting;

    /// <summary>The same rule as the search filter (ADR-0002): shared with everyone, or with one of the user's groups.</summary>
    public bool IsVisibleTo(IEnumerable<string> userGroups) =>
        AllowedGroups.Intersect(userGroups.Append(AccessGroups.Everyone), StringComparer.OrdinalIgnoreCase).Any();
}
