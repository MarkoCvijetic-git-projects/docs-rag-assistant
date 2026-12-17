using DocsRag.Domain.Documents;
using DocsRag.Evals.Datasets;

namespace DocsRag.Evals.Retrieval;

public sealed record QuestionScore(int? FirstHitRank, double Ndcg)
{
    public double ReciprocalRank => FirstHitRank is { } rank ? 1.0 / rank : 0;

    public bool HitAt(int k) => FirstHitRank <= k;
}

public sealed record MetricSet(int Questions, double Recall1, double Recall3, double Recall5, double Recall10, double Mrr, double Ndcg10)
{
    public static MetricSet From(IReadOnlyCollection<QuestionScore> scores)
    {
        if (scores.Count == 0)
        {
            return new MetricSet(0, 0, 0, 0, 0, 0, 0);
        }

        return new MetricSet(
            scores.Count,
            scores.Average(s => s.HitAt(1) ? 1.0 : 0),
            scores.Average(s => s.HitAt(3) ? 1.0 : 0),
            scores.Average(s => s.HitAt(5) ? 1.0 : 0),
            scores.Average(s => s.HitAt(10) ? 1.0 : 0),
            scores.Average(s => s.ReciprocalRank),
            scores.Average(s => s.Ndcg));
    }
}

public static class RankingMetrics
{
    public const int Depth = 10;

    /// <summary>
    /// Scores one ranked list against the expected sources, with binary relevance.
    /// Recall@k counts a question as found when any expected source is in the top k (SPEC §13.2), and MRR uses the
    /// first such rank. For nDCG each expected source earns its gain once, at the first chunk that matches it:
    /// a section split into three chunks is one relevant item, not three, so nDCG means the same for every chunker.
    /// At document level, sources in the same document collapse into one.
    /// </summary>
    public static QuestionScore Score(IReadOnlyList<Chunk> ranked, IReadOnlyList<ExpectedSource> expected, MatchLevel level)
    {
        var targets = level == MatchLevel.Document
            ? expected.DistinctBy(e => e.DocumentId).ToList()
            : expected.ToList();

        var credited = new bool[targets.Count];
        int? firstHit = null;
        double dcg = 0;

        for (var i = 0; i < ranked.Count; i++)
        {
            if (!targets.Any(t => t.Matches(ranked[i], level)))
            {
                continue;
            }

            firstHit ??= i + 1;

            var uncredited = Enumerable.Range(0, targets.Count)
                .FirstOrDefault(j => !credited[j] && targets[j].Matches(ranked[i], level), -1);
            if (uncredited >= 0 && i < Depth)
            {
                credited[uncredited] = true;
                dcg += Gain(i);
            }
        }

        var ideal = Enumerable.Range(0, Math.Min(targets.Count, Depth)).Sum(Gain);
        return new QuestionScore(firstHit, ideal == 0 ? 0 : dcg / ideal);
    }

    private static double Gain(int index) => 1 / Math.Log2(index + 2);
}
