using DocsRag.Application.Retrieval;

namespace DocsRag.Evals.Answers;

/// <summary>
/// Keeps the chunks of the last retrieval, so the judge can see the sources the answer was written from.
/// The answer only lists their IDs (<c>SourceChunkIds</c>). Questions run one at a time, so "last" is the current one.
/// </summary>
public sealed class RecordingRetriever(IRetriever inner) : IRetriever
{
    public string Name => inner.Name;

    public IReadOnlyList<RetrievedChunk> Last { get; private set; } = [];

    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        Last = await inner.RetrieveAsync(query, cancellationToken);
        return Last;
    }
}
