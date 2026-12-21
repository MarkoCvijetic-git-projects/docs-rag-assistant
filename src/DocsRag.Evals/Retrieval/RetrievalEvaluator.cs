using System.Diagnostics;
using DocsRag.Application.Retrieval;
using DocsRag.Evals.Datasets;

namespace DocsRag.Evals.Retrieval;

public sealed record RankedChunk(int Rank, string Source, string HeadingPath, double Score, bool DocumentHit, bool SectionHit);

public sealed record QuestionResult(
    string Id,
    string Question,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> ExpectedSources,
    QuestionScore Document,
    QuestionScore Section,
    long LatencyMs,
    IReadOnlyList<RankedChunk> Retrieved);

/// <summary>
/// Runs the answerable questions of a dataset through an <see cref="IRetriever"/> and scores each ranked list.
/// Unanswerable questions have no expected sources, so they are left to the answer-quality evals (#16).
/// </summary>
public sealed class RetrievalEvaluator(IRetriever retriever, IReadOnlyDictionary<string, string> documentNames)
{
    public async Task<IReadOnlyList<QuestionResult>> RunAsync(
        IEnumerable<EvalRecord> records,
        Action<QuestionResult>? onResult = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<QuestionResult>();

        foreach (var record in records.Where(r => r.ShouldAnswer))
        {
            var expected = record.ExpectedSources.Select(ExpectedSource.Parse).ToList();

            var stopwatch = Stopwatch.StartNew();
            var retrieved = await retriever.RetrieveAsync(
                new RetrievalQuery(record.Question, record.UserGroups, RankingMetrics.Depth), cancellationToken);
            stopwatch.Stop();

            var chunks = retrieved.Select(r => r.Chunk).ToList();
            var result = new QuestionResult(
                record.Id,
                record.Question,
                record.Tags,
                record.ExpectedSources,
                RankingMetrics.Score(chunks, expected, MatchLevel.Document),
                RankingMetrics.Score(chunks, expected, MatchLevel.Section),
                stopwatch.ElapsedMilliseconds,
                retrieved.Select((r, i) => new RankedChunk(
                    i + 1,
                    documentNames.GetValueOrDefault(r.Chunk.DocumentId, r.Chunk.DocumentId),
                    r.Chunk.HeadingPath,
                    r.Score,
                    expected.Any(e => e.Matches(r.Chunk, MatchLevel.Document)),
                    expected.Any(e => e.Matches(r.Chunk, MatchLevel.Section)))).ToList());

            results.Add(result);
            onResult?.Invoke(result);
        }

        return results;
    }
}
