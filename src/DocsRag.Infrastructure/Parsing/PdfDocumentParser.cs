using System.Text;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Parses PDF files (SPEC §9.1). A PDF has no paragraphs or headings, only letters at positions on a page. The parser
/// rebuilds the rest: letters → words → text blocks → reading order, and lines in a larger or bold font become headings.
/// Scanned pages are images without letters, so they give no text (ADR-0009).
/// </summary>
public sealed class PdfDocumentParser : IDocumentParser
{
    // How much larger than the body text a heading is.
    private const double HeadingScale = 1.15;

    // Longer text in a large or bold font is an introduction or a warning, not a heading.
    private const int MaxHeadingLength = 200;

    // Share of the page height at the top and at the bottom where headers and footers are.
    private const double MarginShare = 0.12;

    public SourceType SourceType => SourceType.Pdf;

    public async Task<ParsedDocument> ParseAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // PDF readers jump around in the file. On a blob stream every jump could be a request, so it is read once (max 20 MB).
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);

        try
        {
            using var pdf = PdfDocument.Open(buffer.ToArray());
            return Parse(pdf, fileName, cancellationToken);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // The file is in memory, so nothing here is temporary: PdfPig throws many exception types for damaged and
            // encrypted files, and all of them would fail again on a retry.
            throw new InvalidDataException("The PDF can't be read.", ex);
        }
    }

    private static ParsedDocument Parse(PdfDocument pdf, string fileName, CancellationToken cancellationToken)
    {
        var pages = new List<(int Number, List<Line> Lines)>();
        foreach (var page in pdf.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            pages.Add((page.Number, ReadLines(page)));
        }

        RemoveRepeatedMargins(pages.ConvertAll(p => p.Lines));

        // The body size is the size of most text. Each larger size is one heading level, the largest is level 1.
        // Bold lines in the body size come after those, as the lowest level.
        var lines = pages.SelectMany(p => p.Lines).ToList();
        var body = lines.GroupBy(l => (l.Size, l.IsBold)).MaxBy(g => g.Sum(l => l.Text.Length))?.Key ?? default;
        var headingSizes = lines
            .Where(l => l.Size >= body.Size * HeadingScale && l.Text.Any(char.IsLetter))
            .Select(l => l.Size)
            .Distinct()
            .OrderDescending()
            .ToList();

        var sections = new SectionBuilder();
        foreach (var (number, pageLines) in pages)
        {
            sections.StartPage(number);
            AddLines(sections, pageLines, Level);
        }

        // The visible title goes first: the metadata title is often left over from a template or an old file name.
        var metadataTitle = pdf.Information.Title?.Trim();
        var title = sections.OnlyTopHeading
            ?? (string.IsNullOrEmpty(metadataTitle) ? Path.GetFileNameWithoutExtension(fileName) : metadataTitle);

        return new ParsedDocument(title, SourceType.Pdf, sections.Build(title));

        // 0 is body text.
        int Level(Line line) =>
            headingSizes.IndexOf(line.Size) is var index and >= 0 ? index + 1
            : line.IsBold && !body.IsBold && line.Size >= body.Size ? headingSizes.Count + 1
            : 0;
    }

    // The lines of a page in reading order.
    private static List<Line> ReadLines(Page page)
    {
        // Letters are grouped by distance, so columns stay apart instead of being read straight across the page.
        // Rotated text is a watermark or a chart label, never part of the running text.
        var words = page.GetWords(NearestNeighbourWordExtractor.Instance)
            .Where(w => w.TextOrientation == TextOrientation.Horizontal && !string.IsNullOrWhiteSpace(w.Text))
            .ToList();
        if (words.Count == 0)
        {
            return [];
        }

        return
        [
            .. UnsupervisedReadingOrderDetector.Instance.Get(DocstrumBoundingBoxes.Instance.GetBlocks(words))
                .OrderBy(block => block.ReadingOrder)
                .SelectMany((block, i) => block.TextLines.Select(line => ToLine(line, i, page.Height))),
        ];
    }

    private static Line ToLine(TextLine line, int block, double pageHeight)
    {
        var letters = line.Words.SelectMany(w => w.Letters).ToList();

        // The size of most letters, so a footnote mark doesn't change it. Rounded to half a point, because the same style
        // can come out as 11.96 and 12.
        var size = letters
            .GroupBy(l => Math.Round(l.PointSize * 2, MidpointRounding.AwayFromZero) / 2)
            .MaxBy(g => g.Count())!.Key;

        // Fonts often join "fi" and "fl" into one character. Left like that, a keyword search for "benefit" finds nothing.
        var text = string.Concat(line.Text.Trim().Select(c =>
            c is >= '\uFB00' and <= '\uFB06' ? c.ToString().Normalize(NormalizationForm.FormKC) : c.ToString()));

        var box = line.BoundingBox;
        return new Line(
            text,
            block,
            size,
            letters.All(l => l.FontName?.Contains("bold", StringComparison.OrdinalIgnoreCase) == true),
            box.Bottom,
            box.Top,
            box.Bottom > pageHeight * (1 - MarginShare) || box.Top < pageHeight * MarginShare);
    }

    // Headers and footers would end up in the middle of the text of every page. They are lines in the top or bottom margin
    // that are the same on at least half of the pages, apart from the page number.
    private static void RemoveRepeatedMargins(List<List<Line>> pages)
    {
        var repeated = pages
            .SelectMany(lines => lines.Where(l => l.InMargin).Select(WithoutDigits).Distinct())
            .GroupBy(text => text)
            .Where(g => g.Count() >= Math.Max(3, pages.Count / 2.0))
            .Select(g => g.Key)
            .ToHashSet();

        foreach (var lines in pages)
        {
            lines.RemoveAll(l => l.InMargin && repeated.Contains(WithoutDigits(l)));
        }

        static string WithoutDigits(Line line) => string.Concat(line.Text.Where(c => !char.IsDigit(c)));
    }

    // Joins the lines of one paragraph or one wrapped heading. A block can hold a heading and the paragraph under it,
    // so a new part also starts where the level changes.
    private static void AddLines(SectionBuilder sections, List<Line> lines, Func<Line, int> levelOf)
    {
        for (var start = 0; start < lines.Count;)
        {
            var level = levelOf(lines[start]);
            var end = start + 1;
            while (end < lines.Count && levelOf(lines[end]) == level && Continues(lines[end - 1], lines[end], isHeading: level > 0))
            {
                end++;
            }

            var text = string.Join(' ', lines[start..end].Select(l => l.Text));
            if (level > 0 && text.Length <= MaxHeadingLength && text.Any(char.IsLetter))
            {
                sections.AddHeading(level, text);
            }
            else
            {
                sections.AddText(text);
            }

            start = end;
        }

        // A large heading can fall apart into blocks: its number ("2" and "Leave") or its second line.
        static bool Continues(Line previous, Line next, bool isHeading) =>
            previous.Block == next.Block
            || (isHeading && Math.Max(previous.Bottom, next.Bottom) - Math.Min(previous.Top, next.Top) < previous.Size * 0.75);
    }

    private sealed record Line(string Text, int Block, double Size, bool IsBold, double Bottom, double Top, bool InMargin);
}
