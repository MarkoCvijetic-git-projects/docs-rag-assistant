using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;

namespace DocsRag.Evals.Answers;

/// <summary>The numbered sources the answer could cite, in prompt order: <c>[1]</c> is the first.</summary>
public sealed class CitationSourcesContext(IReadOnlyList<string> sources)
    : EvaluationContext(ContextName, Format(sources))
{
    public const string ContextName = "Citation sources";

    public IReadOnlyList<string> Sources { get; } = sources;

    private static string Format(IReadOnlyList<string> sources) =>
        string.Join("\n\n", sources.Select((s, i) => $"[{i + 1}] {s}"));
}

/// <summary>
/// Citation accuracy (SPEC §13.2): for every <c>[n]</c> in the answer, the judge decides whether source n supports
/// the sentence that cites it. The library has no evaluator for this, so it is a small custom one.
/// All claims of an answer go to the judge in one call.
/// </summary>
public sealed class CitationAccuracyEvaluator : IEvaluator
{
    public const string CheckedMetricName = "Citations checked";
    public const string SupportedMetricName = "Citations supported";

    private const string Instructions = """
        You check the citations of an answer against its sources.
        For each numbered claim, decide whether the cited source supports the claim: the source must state it or directly imply it.
        A claim that is true but not in the cited source is not supported.
        Reply with JSON only, in this shape: {"results":[{"claim":1,"supported":true}]}
        """;

    public IReadOnlyCollection<string> EvaluationMetricNames { get; } = [CheckedMetricName, SupportedMetricName];

    public async ValueTask<EvaluationResult> EvaluateAsync(
        IEnumerable<ChatMessage> messages,
        ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null,
        IEnumerable<EvaluationContext>? additionalContext = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modelResponse);

        var sources = additionalContext?.OfType<CitationSourcesContext>().FirstOrDefault()?.Sources ?? [];
        var claims = CitedClaims.Extract(modelResponse.Text);
        var checkable = claims.Where(c => c.Source >= 1 && c.Source <= sources.Count).ToList();

        if (checkable.Count == 0 || chatConfiguration is null)
        {
            return Result(checkable.Count, checkable.Count == 0 ? 0 : null, "No citation to check.");
        }

        ChatMessage[] prompt =
        [
            new(ChatRole.System, Instructions),
            new(ChatRole.User, BuildPrompt(checkable, sources)),
        ];
        var response = await chatConfiguration.ChatClient.GetResponseAsync(prompt, cancellationToken: cancellationToken);
        var supported = ParseSupported(response.Text, checkable.Count);

        return Result(checkable.Count, supported, supported is null ? $"Unreadable judge reply: {response.Text}" : null);
    }

    /// <summary>Counts the supported claims in the judge's JSON reply; null when the reply can't be read.</summary>
    public static int? ParseSupported(string reply, int claimCount)
    {
        var start = reply.IndexOf('{', StringComparison.Ordinal);
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(reply[start..(end + 1)]);
            var supported = json.RootElement.GetProperty("results").EnumerateArray()
                .Where(r => r.GetProperty("supported").GetBoolean())
                .Select(r => r.GetProperty("claim").GetInt32())
                .Where(n => n >= 1 && n <= claimCount)
                .Distinct()
                .Count();
            return supported;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string BuildPrompt(IReadOnlyList<CitedClaim> claims, IReadOnlyList<string> sources)
    {
        var builder = new StringBuilder("Sources:\n");
        foreach (var n in claims.Select(c => c.Source).Distinct().Order())
        {
            builder.Append(CultureInfo.InvariantCulture, $"<source id=\"{n}\">\n{sources[n - 1]}\n</source>\n");
        }

        builder.Append("\nClaims:\n");
        for (var i = 0; i < claims.Count; i++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"{i + 1}. (cites source {claims[i].Source}) {claims[i].Claim}\n");
        }

        return builder.ToString();
    }

    private static EvaluationResult Result(int claimCount, int? supported, string? reason) => new(
        new NumericMetric(CheckedMetricName, claimCount, reason),
        new NumericMetric(SupportedMetricName, supported, reason));
}
