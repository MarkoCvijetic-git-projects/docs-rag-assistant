using System.Text.Json;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// The fields a query reads back from the index: everything in <see cref="ChunkSearchDocument"/> except the vector
/// and the access fields.
/// <para>
/// A separate read model keeps responses small: a 1024-float vector is about 10 KB of JSON per chunk, and nothing after
/// retrieval needs it. It also keeps <c>allowedGroups</c> out of results, so group IDs never travel further than they must.
/// </para>
/// </summary>
public sealed class ChunkSearchResult
{
    public required string Id { get; init; }

    public required string DocumentId { get; init; }

    public required int Version { get; init; }

    public required string Title { get; init; }

    public required string HeadingPath { get; init; }

    public required string Content { get; init; }

    public required string SourceType { get; init; }

    public int? Page { get; init; }

    public required int Ordinal { get; init; }

    public string? SourceUrl { get; init; }

    public required int TokenCount { get; init; }

    /// <summary>
    /// Field names for <c>SearchOptions.Select</c>, derived from this class, so the query asks for exactly the
    /// properties that are read. camelCase, like the serializer (<see cref="ChunkIndexSchema.Serializer"/>).
    /// </summary>
    public static IReadOnlyList<string> SelectFields { get; } =
        [.. typeof(ChunkSearchResult).GetProperties()
            .Where(p => p.CanWrite) // instance data properties only, not the static SelectFields itself
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))];

    /// <summary>Maps a search hit to the Application layer's result type.</summary>
    public RetrievedChunk ToRetrievedChunk(double score) => new(
        Id,
        new Chunk
        {
            DocumentId = DocumentId,
            Ordinal = Ordinal,
            Title = Title,
            HeadingPath = HeadingPath,
            Content = Content,
            TokenCount = TokenCount,
            // "markdown" → SourceType.Markdown. ignoreCase because the index stores the lower-case form.
            SourceType = Enum.Parse<SourceType>(SourceType, ignoreCase: true),
            SourceUrl = SourceUrl,
            Page = Page,
        },
        Version,
        score);
}
