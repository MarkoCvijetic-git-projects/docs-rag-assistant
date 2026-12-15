using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Parses Markdown into plain-text sections, one per heading (SPEC §9.1).
/// Markdig builds a syntax tree (blocks such as headings, paragraphs, lists, tables), so the parser walks the tree
/// instead of matching text with regular expressions, which would break on headings inside code blocks and similar cases.
/// </summary>
public sealed class MarkdownDocumentParser : IDocumentParser
{
    // A Markdig pipeline is immutable and thread-safe, so one instance is shared by every parse.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter() // the "---" block at the top becomes a YamlFrontMatterBlock instead of a thematic break + text
        .UsePipeTables()      // "| a | b |" tables become Table blocks instead of paragraphs full of pipes
        .Build();

    public SourceType SourceType => SourceType.Markdown;

    public async Task<ParsedDocument> ParseAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        // leaveOpen: the caller owns the stream (it may be a blob stream it wants to dispose of itself).
        using var reader = new StreamReader(content, leaveOpen: true);
        var markdown = await reader.ReadToEndAsync(cancellationToken);

        return Parse(markdown, fileName);
    }

    /// <summary>Synchronous core, also used by tests that start from a string.</summary>
    public static ParsedDocument Parse(string markdown, string fileName)
    {
        var syntaxTree = Markdown.Parse(markdown, Pipeline);

        var frontMatter = FrontMatter.Read(syntaxTree.Descendants<YamlFrontMatterBlock>().FirstOrDefault());

        // Title fallback chain: front matter, then the first H1, then the file name ("annual-leave.md" -> "annual-leave").
        var firstH1 = syntaxTree.OfType<HeadingBlock>().FirstOrDefault(h => h.Level == 1);
        var title = frontMatter.GetValueOrDefault("title")
            ?? (firstH1 is null ? null : PlainTextWriter.InlineText(firstH1.Inline))
            ?? Path.GetFileNameWithoutExtension(fileName);

        var sections = SplitIntoSections(syntaxTree, title);

        return new ParsedDocument(title, SourceType.Markdown, sections, frontMatter.GetValueOrDefault("source_url"));
    }

    // Walks the top-level blocks and starts a new section at every heading.
    // Only top-level headings count: a heading inside a list or a quote is content, not document structure.
    private static List<DocumentSection> SplitIntoSections(MarkdownDocument syntaxTree, string title)
    {
        var sections = new List<DocumentSection>();

        // Open headings from the outermost to the current one, e.g. [(1, "Handbook"), (2, "Leave"), (3, "Annual leave")].
        var headingStack = new List<(int Level, string Text)>();
        var body = new List<string>();

        foreach (var block in syntaxTree)
        {
            if (block is HeadingBlock heading)
            {
                Flush();

                // A new heading closes every open heading at the same or a deeper level:
                // after "## Leave / ### Annual leave", a "## Pay" replaces both with "Pay".
                headingStack.RemoveAll(h => h.Level >= heading.Level);
                headingStack.Add((heading.Level, PlainTextWriter.InlineText(heading.Inline)));
                continue;
            }

            var text = PlainTextWriter.BlockText(block);
            if (text.Length > 0)
            {
                body.Add(text);
            }
        }

        Flush();
        return sections;

        // Local function: closes the current section (if it has any text) under the current heading path.
        void Flush()
        {
            if (body.Count == 0)
            {
                return; // a heading directly followed by a sub-heading has no text of its own; its name lives on in the sub-heading's path
            }

            var headings = headingStack
                // The H1 that repeats the title is not part of the path: the title is stored separately, and the
                // embedded text is "{title} > {headingPath}" (SPEC §9.3), so keeping it would repeat it.
                .Where(h => !(h.Level == 1 && string.Equals(h.Text, title, StringComparison.OrdinalIgnoreCase)))
                .Select(h => h.Text)
                .ToArray();

            sections.Add(new DocumentSection(headings, string.Join("\n\n", body)));
            body.Clear();
        }
    }
}
