using Markdig.Extensions.Yaml;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Reads the flat <c>key: value</c> pairs of a YAML front matter block.
/// Deliberately not a YAML library: the documents only need top-level scalar values (title, source_url),
/// and a full YAML parser would be a dependency for features we never read (lists, nesting, anchors).
/// Lines that are not <c>key: value</c> (list items, nested keys) are skipped.
/// </summary>
internal static class FrontMatter
{
    public static Dictionary<string, string> Read(YamlFrontMatterBlock? block)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (block is null)
        {
            return values;
        }

        // Markdig keeps the raw lines of the block (without the "---" fences) in block.Lines.
        foreach (var line in block.Lines.Lines.Take(block.Lines.Count))
        {
            var text = line.Slice.ToString();

            // Indented lines belong to a nested value; "- x" lines are list items. Neither is a top-level key.
            if (text.Length == 0 || char.IsWhiteSpace(text[0]) || text.StartsWith('-'))
            {
                continue;
            }

            var colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var key = text[..colon].Trim();
            var value = Unquote(text[(colon + 1)..].Trim());

            // An empty value means a nested block follows ("tags:" then "  - a"): nothing to store at this level.
            if (value.Length > 0)
            {
                values[key] = value;
            }
        }

        return values;
    }

    // Strips one pair of matching quotes: "Automation" -> Automation, 'It''s' -> It's.
    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == value[^1] && value[0] is '"' or '\'')
        {
            var inner = value[1..^1];

            // YAML escapes a quote inside single quotes by doubling it, and inside double quotes with a backslash.
            return value[0] == '\'' ? inner.Replace("''", "'", StringComparison.Ordinal) : inner.Replace("\\\"", "\"", StringComparison.Ordinal);
        }

        return value;
    }
}
