using System.Globalization;
using System.Text.RegularExpressions;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Answers;

namespace DocsRag.Application.Chat;

public sealed record CitedText(string Text, IReadOnlyList<Citation> Citations, int UnknownMarkers);

public static partial class CitationMapper
{
    public const int SnippetLength = 240;

    public static CitedText Map(string answer, IReadOnlyList<RetrievedChunk> sources)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(sources);

        var cited = new SortedSet<int>();
        var unknown = 0;

        var text = Marker().Replace(answer, match =>
        {
            var valid = new List<int>();
            foreach (var part in match.Groups[1].Value.Split(','))
            {
                if (int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                    && n >= 1 && n <= sources.Count)
                {
                    if (!valid.Contains(n))
                    {
                        valid.Add(n);
                    }
                }
                else
                {
                    unknown++;
                }
            }

            cited.UnionWith(valid);
            return string.Concat(valid.Select(n => $"[{n}]"));
        });

        if (unknown > 0)
        {
            text = SpaceBeforePunctuation().Replace(text, string.Empty);
        }

        var citations = cited.Select(n => ToCitation(n, sources[n - 1])).ToList();
        return new CitedText(text.Trim(), citations, unknown);
    }

    public static bool IsRefusal(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Contains(AnswerPrompt.RefusalText.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
    }

    public static string Snippet(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var text = Whitespace().Replace(content, " ").Trim();
        if (text.Length <= SnippetLength)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', SnippetLength);
        return string.Concat(text.AsSpan(0, cut > 0 ? cut : SnippetLength), "…");
    }

    private static Citation ToCitation(int n, RetrievedChunk source) => new(
        n,
        source.Chunk.DocumentId,
        source.Chunk.Title,
        source.Chunk.HeadingPath,
        source.Chunk.Page,
        source.Chunk.SourceUrl,
        Snippet(source.Chunk.Content));

    [GeneratedRegex(@"\[(\d+(?:\s*,\s*\d+)*)\]")]
    private static partial Regex Marker();

    [GeneratedRegex(@"[ \t]+(?=[.,;:!?)]|$)", RegexOptions.Multiline)]
    private static partial Regex SpaceBeforePunctuation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
