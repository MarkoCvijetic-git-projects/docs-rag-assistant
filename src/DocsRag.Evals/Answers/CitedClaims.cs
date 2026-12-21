using System.Globalization;
using System.Text.RegularExpressions;

namespace DocsRag.Evals.Answers;

/// <summary>A sentence of the answer and one source number it cites.</summary>
public sealed record CitedClaim(string Claim, int Source);

public static partial class CitedClaims
{
    /// <summary>
    /// Splits an answer into sentences and pairs each sentence with every <c>[n]</c> it carries.
    /// "Use X [1][2]." gives two claims: ("Use X.", 1) and ("Use X.", 2), because each citation is checked on its own.
    /// </summary>
    public static IReadOnlyList<CitedClaim> Extract(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        var claims = new List<CitedClaim>();
        foreach (var sentence in SentenceBreak().Split(answer))
        {
            var markers = Marker().Matches(sentence);
            if (markers.Count == 0)
            {
                continue;
            }

            var claim = SpaceBeforePunctuation().Replace(Marker().Replace(sentence, string.Empty), string.Empty).Trim();
            foreach (var source in markers.Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct())
            {
                claims.Add(new CitedClaim(claim, source));
            }
        }

        return claims;
    }

    // A sentence ends at . ! or ? followed by whitespace, after any citation markers, or at a line break.
    [GeneratedRegex(@"(?<=[.!?](?:\[\d+\])*)\s+|\n+")]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"\[(\d+)\]")]
    private static partial Regex Marker();

    [GeneratedRegex(@"[ \t]+(?=[.,;:!?]|$)")]
    private static partial Regex SpaceBeforePunctuation();
}
