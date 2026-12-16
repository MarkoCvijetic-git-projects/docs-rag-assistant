using DocsRag.Domain.Documents;

namespace DocsRag.Application.Ingestion;

/// <summary>
/// Port for splitting a parsed document into chunks (SPEC §9.2). Strategies are swappable by configuration,
/// so the same documents can be chunked in different ways and compared in evals.
/// </summary>
public interface IChunker
{
    /// <summary>
    /// Short strategy name (<c>fixed</c>, <c>structure</c>). Recorded with every eval result (FR-17),
    /// so a metric can always be traced back to the chunking that produced it.
    /// </summary>
    string Name { get; }

    /// <summary>Splits a document into chunks, numbered from 0 in document order.</summary>
    IReadOnlyList<Chunk> Split(string documentId, ParsedDocument document);
}
