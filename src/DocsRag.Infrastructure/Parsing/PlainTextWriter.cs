using System.Text;
using Markdig.Extensions.Tables;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Turns Markdig syntax nodes into plain text for embedding and for the LLM prompt.
/// Markup characters (<c>**</c>, <c>[]()</c>, <c>#</c>) carry no meaning for an embedding and cost tokens,
/// so they are removed. Structure that does carry meaning is kept in a light form: list bullets and numbers,
/// table rows as <c>a | b</c>, and code blocks with their fences.
/// </summary>
internal static class PlainTextWriter
{
    /// <summary>Plain text of one block, without leading or trailing blank lines. Empty for blocks with no text.</summary>
    public static string BlockText(Block block)
    {
        var builder = new StringBuilder();
        WriteBlock(builder, block);
        return Normalize(builder.ToString());
    }

    /// <summary>Plain text of a run of inline elements (the content of a paragraph or a heading).</summary>
    public static string InlineText(ContainerInline? inlines)
    {
        var builder = new StringBuilder();
        WriteInlines(builder, inlines);
        return builder.ToString().Trim();
    }

    private static void WriteBlock(StringBuilder builder, Block block)
    {
        switch (block)
        {
            // Metadata and markup with no readable text.
            case YamlFrontMatterBlock:
            case LinkReferenceDefinitionGroup:
            case LinkReferenceDefinition: // since Markdig 1.8.0 definitions stay where they are written, outside the group
            case ThematicBreakBlock:
            // Raw HTML (comments, <div>, <br>) is dropped: the corpus has none left after cleaning (ADR-0006),
            // and stripping tags reliably from arbitrary HTML is its own problem.
            case HtmlBlock:
                return;

            case FencedCodeBlock fenced:
                // Code is kept exactly as written, with its fences and language, so the LLM sees it as code.
                builder.Append(fenced.FencedChar, fenced.OpeningFencedCharCount).Append(fenced.Info).Append('\n');
                AppendLines(builder, fenced);
                builder.Append(fenced.FencedChar, fenced.OpeningFencedCharCount).Append("\n\n");
                return;

            case CodeBlock indented:
                AppendLines(builder, indented);
                builder.Append('\n');
                return;

            case Table table:
                WriteTable(builder, table);
                return;

            case ListBlock list:
                WriteList(builder, list);
                return;

            case LeafBlock leaf when leaf.Inline is not null:
                // Paragraphs and headings nested in lists or quotes.
                WriteInlines(builder, leaf.Inline);
                builder.Append("\n\n");
                return;

            case ContainerBlock container:
                // Quotes and anything else that only groups other blocks: write the children in order.
                // A quote loses its ">" marker; the corpus uses quotes for callouts, which already start with "Note:".
                foreach (var child in container)
                {
                    WriteBlock(builder, child);
                }

                return;

            case LeafBlock leaf:
                AppendLines(builder, leaf);
                builder.Append('\n');
                return;
        }
    }

    // "- item" for bullet lists, "1. item" for ordered lists (keeping the list's start number).
    // Continuation lines of an item are indented, so a nested list stays readable as a nested list.
    private static void WriteList(StringBuilder builder, ListBlock list)
    {
        var number = int.TryParse(list.OrderedStart, out var start) ? start : 1;

        // A "tight" list (no blank lines between items in the source) stays tight; a "loose" one keeps its blank lines.
        var separator = list.IsLoose ? "\n\n" : "\n";

        foreach (var item in list.OfType<ListItemBlock>())
        {
            var marker = list.IsOrdered ? $"{number++}. " : "- ";
            var indent = new string(' ', marker.Length);

            var itemText = string.Join(separator, item.Select(BlockText).Where(text => text.Length > 0));
            var lines = itemText.Split('\n');
            builder.Append(marker).Append(lines[0]).Append('\n');
            foreach (var line in lines.Skip(1))
            {
                // Blank lines stay blank instead of becoming lines of spaces.
                builder.Append(line.Length == 0 ? string.Empty : indent + line).Append('\n');
            }

            if (list.IsLoose)
            {
                builder.Append('\n');
            }
        }

        builder.Append('\n');
    }

    // One row per line, cells separated by " | ". The "|---|" separator row is not part of the syntax tree.
    private static void WriteTable(StringBuilder builder, Table table)
    {
        foreach (var row in table.OfType<TableRow>())
        {
            var cells = row.OfType<TableCell>().Select(cell => Normalize(string.Concat(cell.Select(BlockText))).Replace('\n', ' '));
            builder.AppendJoin(" | ", cells).Append('\n');
        }

        builder.Append('\n');
    }

    private static void WriteInlines(StringBuilder builder, ContainerInline? inlines)
    {
        if (inlines is null)
        {
            return;
        }

        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    builder.Append(literal.Content.ToString());
                    break;

                case CodeInline code:
                    builder.Append(code.Content);
                    break;

                case LineBreakInline lineBreak:
                    // A soft break is just a wrapped source line, so it reads as a space; a hard break is a real new line.
                    builder.Append(lineBreak.IsHard ? '\n' : ' ');
                    break;

                case HtmlEntityInline entity:
                    builder.Append(entity.Transcoded.ToString()); // "&amp;" -> "&"
                    break;

                case AutolinkInline autolink:
                    builder.Append(autolink.Url);
                    break;

                case HtmlInline:
                    break;

                // Links and images keep only their visible text (for an image: the alt text). The URL is dropped:
                // it is noise for an embedding, and the document's own source URL is stored on the chunk anyway.
                // Emphasis and every other container fall through here as well and keep their children's text.
                case ContainerInline container:
                    WriteInlines(builder, container);
                    break;
            }
        }
    }

    private static void AppendLines(StringBuilder builder, LeafBlock leaf)
    {
        // block.Lines holds the raw source lines; Count is the number in use (the array can be larger).
        foreach (var line in leaf.Lines.Lines.Take(leaf.Lines.Count))
        {
            builder.Append(line.Slice.ToString()).Append('\n');
        }
    }

    // Trims trailing spaces on each line, removes leading and trailing blank lines,
    // and collapses runs of blank lines into one, so blocks are always separated by exactly one blank line.
    private static string Normalize(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => line.TrimEnd());

        var builder = new StringBuilder();
        var previousBlank = true; // true at the start, so leading blank lines are skipped
        foreach (var line in lines)
        {
            var blank = line.Length == 0;
            if (blank && previousBlank)
            {
                continue;
            }

            builder.Append(line).Append('\n');
            previousBlank = blank;
        }

        return builder.ToString().TrimEnd('\n');
    }
}
