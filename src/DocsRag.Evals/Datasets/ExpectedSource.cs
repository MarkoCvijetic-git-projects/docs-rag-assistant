using DocsRag.Domain.Documents;

namespace DocsRag.Evals.Datasets;

/// <summary>
/// One entry of <c>expectedSources</c>: <c>&lt;corpus path&gt;#&lt;heading path&gt;</c>, or only the path for the whole
/// document (ADR-0007).
/// </summary>
public sealed record ExpectedSource(string Path, string? HeadingPath)
{
    public string DocumentId { get; } = Domain.Documents.DocumentId.FromName(Path);

    public static ExpectedSource Parse(string value)
    {
        var hash = value.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? new(value, null) : new(value[..hash], value[(hash + 1)..]);
    }

    public bool MatchesHeading(string chunkHeadingPath) =>
        HeadingPath is null
        || chunkHeadingPath == HeadingPath
        || chunkHeadingPath.StartsWith(HeadingPath + DocumentSection.HeadingSeparator, StringComparison.Ordinal);

    public bool Matches(Chunk chunk, MatchLevel level) =>
        chunk.DocumentId == DocumentId && (level == MatchLevel.Document || MatchesHeading(chunk.HeadingPath));
}

public enum MatchLevel
{
    Document,
    Section,
}
