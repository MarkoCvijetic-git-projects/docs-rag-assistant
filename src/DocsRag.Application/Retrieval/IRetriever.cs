using DocsRag.Domain.Documents;

namespace DocsRag.Application.Retrieval;

/// <summary>
/// Port for finding the chunks most relevant to a question that the user is allowed to see (SPEC §10.1).
/// <para>
/// Callers pass the user's groups, never a search filter. The implementation builds the filter itself
/// (<c>isActive</c> and <c>allowedGroups</c>), so no caller can forget it or get it wrong: security trimming is a
/// property of the retriever, not a convention every caller has to remember (ADR-0002).
/// </para>
/// </summary>
public interface IRetriever
{
    /// <summary>
    /// Strategy name (<c>vector</c>; later <c>hybrid</c>, <c>hybrid+semantic</c>). Recorded with every eval result and
    /// every answer (FR-14, FR-17), so a result can be traced back to the retrieval that produced it.
    /// </summary>
    string Name { get; }

    /// <summary>Returns up to <see cref="RetrievalQuery.TopK"/> chunks, most relevant first.</summary>
    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default);
}

/// <summary>A question and who is asking it.</summary>
public sealed record RetrievalQuery
{
    /// <summary>Most chunks a query may ask for. More would not fit the prompt's source budget anyway (SPEC §10.1).</summary>
    public const int MaxTopK = 50;

    /// <param name="text">The question, or in M4 the rewritten standalone question.</param>
    /// <param name="userGroups">Entra group object IDs of the user. "Everyone" is added by the retriever.</param>
    /// <param name="topK">How many chunks to return; 5 by default (SPEC §10.1). Evals vary it to measure recall@k.</param>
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

/// <summary>One retrieved chunk with its search score.</summary>
/// <param name="Id">Search-index key of the chunk. Stored with the answer (FR-14), so feedback can be reproduced.</param>
/// <param name="Chunk">Text, title, heading path and source of the chunk: everything a prompt and a citation need.</param>
/// <param name="Version">Version of the document the chunk belongs to.</param>
/// <param name="Score">
/// Relevance score from the search service: higher is more relevant. Only comparable between results of the same
/// query. It is not a probability, and there is no universal threshold for "relevant enough".
/// </param>
public sealed record RetrievedChunk(string Id, Chunk Chunk, int Version, double Score);
