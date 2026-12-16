using DocsRag.Domain.Documents;

namespace DocsRag.Application.Ingestion;

/// <summary>
/// Port for turning an uploaded file into a <see cref="ParsedDocument"/> (SPEC §9.1).
/// There is one implementation per format; ingestion picks the one whose <see cref="SourceType"/> matches the upload.
/// </summary>
public interface IDocumentParser
{
    /// <summary>The format this parser reads.</summary>
    SourceType SourceType { get; }

    /// <summary>Parses a whole file.</summary>
    /// <param name="content">File content. The parser reads it but does not dispose of it.</param>
    /// <param name="fileName">Original file name, used as the title when the document has none.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<ParsedDocument> ParseAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
}
