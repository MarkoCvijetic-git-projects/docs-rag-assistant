using System.Globalization;
using System.Text;
using System.Xml;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using WordDocument = DocumentFormat.OpenXml.Wordprocessing.Document;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Parses Word files (SPEC §9.1). Unlike a PDF, a .docx stores its structure: a heading is a paragraph with a heading
/// style, so nothing has to be guessed from the layout. Headers, footers, footnotes and comments are separate parts of the
/// file and are not read. A .docx has no page numbers: Word calculates them when it opens the file.
/// </summary>
public sealed class DocxDocumentParser : IDocumentParser
{
    // A .docx is a ZIP file, and 20 MB can unpack to gigabytes. Reading stops at this many characters of XML per part.
    private const long MaxCharactersInPart = 50_000_000;

    public SourceType SourceType => SourceType.Docx;

    public async Task<ParsedDocument> ParseAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // The ZIP directory is at the end of the file, so the whole file is needed first (max 20 MB).
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;

        try
        {
            using var word = WordprocessingDocument.Open(
                buffer, isEditable: false, new OpenSettings { MaxCharactersInPart = MaxCharactersInPart });
            return Parse(word, fileName);
        }
        catch (Exception ex) when (ex is OpenXmlPackageException or XmlException or FormatException)
        {
            // Trying again would not help, so the caller must be able to tell these from temporary errors.
            throw new InvalidDataException("The Word file can't be read.", ex);
        }
    }

    private static ParsedDocument Parse(WordprocessingDocument word, string fileName)
    {
        var main = word.MainDocumentPart;
        if (main?.Document is not WordDocument { Body: { } body })
        {
            throw new InvalidDataException("The Word file has no document body.");
        }

        var styles = new WordStyles(main.StyleDefinitionsPart?.Styles);
        var sections = new SectionBuilder();
        string? visibleTitle = null;
        var list = new List<string>();

        foreach (var block in Blocks(body))
        {
            if (block is Table table)
            {
                EndList();
                sections.AddText(TableText(table));
                continue;
            }

            var paragraph = (Paragraph)block;
            var text = ParagraphText(paragraph);
            var style = styles.Of(paragraph);
            if (text.Length == 0 || style.IsTableOfContents)
            {
                continue;
            }

            if (style.IsListItem && style.HeadingLevel is null)
            {
                list.Add("- " + text);
                continue;
            }

            EndList();
            if (style.IsTitle && visibleTitle is null)
            {
                visibleTitle = text;
            }
            else if (style.HeadingLevel is { } level)
            {
                sections.AddHeading(level, text);
            }
            else
            {
                sections.AddText(text);
            }
        }

        EndList();

        // As for PDF, what the reader sees goes before the file properties, which are often left over from a template.
        var propertyTitle = word.PackageProperties.Title?.Trim();
        var title = visibleTitle
            ?? sections.OnlyTopHeading
            ?? (string.IsNullOrEmpty(propertyTitle) ? Path.GetFileNameWithoutExtension(fileName) : propertyTitle);

        return new ParsedDocument(title, SourceType.Docx, sections.Build(title));

        // The items of a list stay together, one per line, as in the Markdown parser.
        void EndList()
        {
            sections.AddText(string.Join('\n', list));
            list.Clear();
        }
    }

    // Paragraphs and tables in document order, also those inside content controls (cover pages, form fields).
    private static IEnumerable<OpenXmlElement> Blocks(OpenXmlElement parent) => parent.ChildElements.SelectMany(child => child switch
    {
        Paragraph or Table => [child],
        SdtBlock or SdtContentBlock or CustomXmlBlock => Blocks(child),
        _ => Enumerable.Empty<OpenXmlElement>(),
    });

    // One row per line, cells separated by " | ", the same form as tables from Markdown.
    private static string TableText(Table table) => string.Join('\n', table.Elements<TableRow>().Select(row => string.Join(
        " | ",
        row.Elements<TableCell>().Select(cell =>
            string.Join(' ', cell.Descendants<Paragraph>().Select(ParagraphText).Where(t => t.Length > 0)).Replace('\n', ' ')))));

    private static string ParagraphText(Paragraph paragraph)
    {
        var builder = new StringBuilder();
        Write(paragraph);
        return builder.ToString().Trim();

        void Write(OpenXmlElement element)
        {
            foreach (var child in element.ChildElements)
            {
                switch (child)
                {
                    case Text text:
                        builder.Append(text.Text);
                        break;
                    case TabChar:
                        builder.Append(' ');
                        break;
                    case Break or CarriageReturn:
                        builder.Append('\n');
                        break;
                    case NoBreakHyphen:
                        builder.Append('-');
                        break;

                    // Text that was moved away with tracked changes, and a second copy of a drawing for old versions of Word.
                    // Deleted text needs no case: it is a DeletedText element, not Text.
                    case MoveFromRun or AlternateContentFallback:
                        break;
                    case Paragraph: // inside a text box
                        builder.Append('\n');
                        Write(child);
                        break;
                    default:
                        Write(child);
                        break;
                }
            }
        }
    }

    private readonly record struct ParagraphStyle(int? HeadingLevel, bool IsTitle, bool IsListItem, bool IsTableOfContents);

    /// <summary>
    /// Finds out what a paragraph is from its style. Style IDs are translated ("Heading1" is "Naslov1" in a Serbian Word),
    /// but the built-in style names inside the file always stay English.
    /// </summary>
    private sealed class WordStyles(Styles? styles)
    {
        private readonly Dictionary<string, Style> _byId = (styles?.Elements<Style>() ?? [])
            .Where(s => s.StyleId?.Value is not null)
            .GroupBy(s => s.StyleId!.Value!)
            .ToDictionary(g => g.Key, g => g.First());

        public ParagraphStyle Of(Paragraph paragraph)
        {
            var properties = paragraph.ParagraphProperties;
            var chain = Chain(properties?.ParagraphStyleId?.Val?.Value);
            var names = chain.Select(s => s.StyleName?.Val?.Value ?? string.Empty).ToList();

            // A company's own style ("Contoso Heading") counts as a heading when it is based on one or sets an outline level.
            var outline = properties?.OutlineLevel?.Val?.Value
                ?? chain.Select(s => s.StyleParagraphProperties?.OutlineLevel?.Val?.Value).FirstOrDefault(v => v is not null);
            var level = outline is { } value ? value + 1 : names.Select(HeadingLevel).FirstOrDefault(l => l is not null);

            // Numbering ID 0 switches off the numbering that the style would give.
            var numbering = properties?.NumberingProperties?.NumberingId?.Val?.Value
                ?? chain.Select(s => s.StyleParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value).FirstOrDefault(v => v is not null);

            return new ParagraphStyle(
                level is >= 1 and <= 9 ? level : null, // outline level 9 in the file means body text
                names.Contains("title", StringComparer.OrdinalIgnoreCase),
                numbering is > 0,
                names.Any(n => n.StartsWith("toc ", StringComparison.OrdinalIgnoreCase)));
        }

        // The style and the styles it is based on. A damaged file could have a loop, so every style is used once.
        private List<Style> Chain(string? id)
        {
            var chain = new List<Style>();
            while (id is not null && _byId.TryGetValue(id, out var style) && !chain.Contains(style))
            {
                chain.Add(style);
                id = style.BasedOn?.Val?.Value;
            }

            return chain;
        }

        private static int? HeadingLevel(string styleName) =>
            styleName.StartsWith("heading ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(styleName.AsSpan("heading ".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var level)
                ? level
                : null;
    }
}
