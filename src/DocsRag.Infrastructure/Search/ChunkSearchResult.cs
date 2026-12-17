using System.Text.Json;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Search;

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

    public static IReadOnlyList<string> SelectFields { get; } =
        [.. typeof(ChunkSearchResult).GetProperties()
            .Where(p => p.CanWrite)
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))];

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
            SourceType = Enum.Parse<SourceType>(SourceType, ignoreCase: true),
            SourceUrl = SourceUrl,
            Page = Page,
        },
        Version,
        score);
}
