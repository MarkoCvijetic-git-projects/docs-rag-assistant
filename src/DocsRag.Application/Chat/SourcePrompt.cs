using System.Text;
using DocsRag.Application.Retrieval;

namespace DocsRag.Application.Chat;

public static class SourcePrompt
{
    public static IReadOnlyList<RetrievedChunk> WithinBudget(IEnumerable<RetrievedChunk> ranked, int tokenBudget)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        ArgumentOutOfRangeException.ThrowIfLessThan(tokenBudget, 1);

        var selected = new List<RetrievedChunk>();
        var used = 0;

        foreach (var retrieved in ranked)
        {
            var tokens = retrieved.Chunk.TokenCount;
            if (selected.Count > 0 && used + tokens > tokenBudget)
            {
                break;
            }

            selected.Add(retrieved);
            used += tokens;
        }

        return selected;
    }

    public static string Build(string question, IReadOnlyList<RetrievedChunk> sources)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(sources);

        var builder = new StringBuilder();
        builder.Append("<sources>\n");

        for (var i = 0; i < sources.Count; i++)
        {
            var chunk = sources[i].Chunk;
            builder
                .Append("<source id=\"").Append(i + 1)
                .Append("\" title=\"").Append(EscapeAttribute(chunk.Title))
                .Append("\" section=\"").Append(EscapeAttribute(chunk.HeadingPath))
                .Append("\">\n")
                .Append(EscapeContent(chunk.Content))
                .Append("\n</source>\n");
        }

        builder.Append("</sources>\n\nQuestion: ").Append(question.Trim());
        return builder.ToString();
    }

    private static string EscapeAttribute(string value) => value
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .ReplaceLineEndings(" ");

    private static string EscapeContent(string value) => value
        .Replace("</source", "&lt;/source", StringComparison.OrdinalIgnoreCase)
        .Replace("<source", "&lt;source", StringComparison.OrdinalIgnoreCase);
}
