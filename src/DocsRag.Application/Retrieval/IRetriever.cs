using DocsRag.Domain.Documents;

namespace DocsRag.Application.Retrieval;

public interface IRetriever
{
    string Name { get; }

    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default);
}

public sealed record RetrievalQuery
{
    public const int MaxTopK = 50;

    public RetrievalQuery(string text, IReadOnlyCollection<string> userGroups, int topK = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(userGroups);
        ArgumentOutOfRangeException.ThrowIfLessThan(topK, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(topK, MaxTopK);

        Text = text;
        UserGroups = userGroups;
        TopK = topK;
    }

    public string Text { get; }

    public IReadOnlyCollection<string> UserGroups { get; }

    public int TopK { get; }
}

public sealed record RetrievedChunk(string Id, Chunk Chunk, int Version, double Score);
