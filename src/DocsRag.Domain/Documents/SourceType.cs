namespace DocsRag.Domain.Documents;

/// <summary>
/// File format a document was uploaded in. Stored on every chunk (<c>sourceType</c> in the search index, SPEC §8.1),
/// so retrieval quality can be compared per format in evals.
/// </summary>
public enum SourceType
{
    Markdown,
    Pdf,
    Docx,
}
