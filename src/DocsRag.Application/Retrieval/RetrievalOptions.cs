namespace DocsRag.Application.Retrieval;

public enum RetrievalStrategy
{
    Vector,
}

public sealed class RetrievalOptions
{
    public RetrievalStrategy Strategy { get; init; } = RetrievalStrategy.Vector;
}
