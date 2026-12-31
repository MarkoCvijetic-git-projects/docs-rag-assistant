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

        // Only top-level headings count: a heading inside a list or a quote is content, not document structure.
        var sections = new SectionBuilder();
        foreach (var block in syntaxTree)
        {
            if (block is HeadingBlock heading)
            {
                sections.AddHeading(heading.Level, PlainTextWriter.InlineText(heading.Inline));
            }
            else
            {
                sections.AddText(PlainTextWriter.BlockText(block));
            }
        }

        // Title fallback chain: front matter, then the first H1, then the file name ("annual-leave.md" -> "annual-leave").
        var title = frontMatter.GetValueOrDefault("title") ?? sections.FirstTopHeading ?? Path.GetFileNameWithoutExtension(fileName);

        return new ParsedDocument(title, SourceType.Markdown, sections.Build(title), frontMatter.GetValueOrDefault("source_url"));
    }
}
