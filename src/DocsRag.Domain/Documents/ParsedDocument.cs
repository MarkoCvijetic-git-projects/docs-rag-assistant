namespace DocsRag.Domain.Documents;

/// <summary>
/// Format-independent result of parsing one file (SPEC §9.1). Every parser (Markdown, Word, PDF) produces this shape,
/// so chunkers never need to know which format a document came from.
/// </summary>
/// <param name="Title">Document title: front matter <c>title</c>, else the first H1, else the file name.</param>
/// <param name="SourceType">Format the document was parsed from.</param>
/// <param name="Sections">Body text split at headings, in document order. Sections with no text are left out.</param>
/// <param name="SourceUrl">Original link to the document, if it has one (e.g. <c>source_url</c> in the corpus front matter).</param>
public sealed record ParsedDocument(
    string Title,
    SourceType SourceType,
    IReadOnlyList<DocumentSection> Sections,
    string? SourceUrl = null);

/// <summary>
/// A run of body text under one heading.
/// </summary>
/// <param name="Headings">
/// Headings from the outermost to the innermost, without the document title,
/// e.g. <c>["Leave", "Annual leave"]</c>. Empty for text before the first heading.
/// </param>
/// <param name="Text">Plain text of the section: Markdown syntax removed, paragraphs separated by a blank line.</param>
/// <param name="Page">1-based page number for formats that have pages (PDF); <c>null</c> otherwise.</param>
public sealed record DocumentSection(IReadOnlyList<string> Headings, string Text, int? Page = null)
{
    /// <summary>Separator used in <see cref="HeadingPath"/>, matching the <c>headingPath</c> example in SPEC §8.1.</summary>
    public const string HeadingSeparator = " > ";

    /// <summary>Headings joined into one string, e.g. <c>Leave &gt; Annual leave</c>.</summary>
    public string HeadingPath => string.Join(HeadingSeparator, Headings);
}
