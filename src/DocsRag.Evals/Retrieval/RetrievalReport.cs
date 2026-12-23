using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DocsRag.Evals.Retrieval;

public sealed record RunInfo(
    DateTimeOffset StartedAt,
    string GitCommit,
    bool GitDirty,
    string Dataset,
    string DatasetSha256,
    string Index,
    string Chunker,
    string Retriever,
    int TopK,
    string EmbeddingModel,
    int EmbeddingDimensions,
    long EmbeddingTokens,
    double DurationSeconds);

public sealed record KindMetrics(string Kind, MetricSet Section);

public sealed record RetrievalReport(
    RunInfo Run,
    MetricSet Document,
    MetricSet Section,
    IReadOnlyList<KindMetrics> ByKind,
    IReadOnlyList<QuestionResult> Questions)
{
    public static readonly string[] Kinds = ["single-section", "multi-section", "multi-doc", "document", "table"];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static RetrievalReport Create(RunInfo run, IReadOnlyList<QuestionResult> questions) => new(
        run,
        MetricSet.From(questions.Select(q => q.Document).ToList()),
        MetricSet.From(questions.Select(q => q.Section).ToList()),
        Kinds
            .Select(kind => new KindMetrics(kind, MetricSet.From(questions.Where(q => q.Tags.Contains(kind)).Select(q => q.Section).ToList())))
            .Where(k => k.Section.Questions > 0)
            .ToList(),
        questions);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static RetrievalReport FromJson(string json) =>
        JsonSerializer.Deserialize<RetrievalReport>(json, JsonOptions) ?? throw new JsonException("The report is empty.");

    public string ToMarkdown()
    {
        var md = new StringBuilder();
        var commit = Run.GitDirty ? $"{Run.GitCommit} (uncommitted changes)" : Run.GitCommit;

        md.AppendLine(Inv($"# Retrieval eval: {Run.Dataset}"));
        md.AppendLine();
        md.AppendLine("| Run | |");
        md.AppendLine("|---|---|");
        md.AppendLine(Inv($"| Date | {Run.StartedAt:yyyy-MM-dd HH:mm} UTC |"));
        md.AppendLine(Inv($"| Commit | `{commit}` |"));
        md.AppendLine(Inv($"| Dataset | {Run.Dataset}, {Section.Questions} answerable questions, sha256 `{Run.DatasetSha256[..12]}` |"));
        md.AppendLine(Inv($"| Index | {Run.Index} |"));
        md.AppendLine(Inv($"| Chunker | {Run.Chunker} |"));
        md.AppendLine(Inv($"| Retriever | {Run.Retriever}, top {Run.TopK} |"));
        md.AppendLine(Inv($"| Embedding model | {Run.EmbeddingModel}, {Run.EmbeddingDimensions} dimensions |"));
        md.AppendLine(Inv($"| Embedding tokens | {Run.EmbeddingTokens:N0} |"));
        md.AppendLine(Inv($"| Duration | {Run.DurationSeconds:0} s |"));
        md.AppendLine();

        md.AppendLine("## Metrics");
        md.AppendLine();
        md.AppendLine("| Level | Recall@1 | Recall@3 | Recall@5 | Recall@10 | MRR | nDCG@10 |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        md.AppendLine(MetricRow("Document", Document));
        md.AppendLine(MetricRow("Section", Section));
        md.AppendLine();
        md.AppendLine("Document level: a chunk from the right document counts. Section level: the chunk's heading path must match the expected section (ADR-0007).");
        md.AppendLine();

        md.AppendLine("## Section level by kind");
        md.AppendLine();
        md.AppendLine("| Kind | Questions | Recall@5 | MRR |");
        md.AppendLine("|---|---|---|---|");
        foreach (var kind in ByKind)
        {
            md.AppendLine(Inv($"| {kind.Kind} | {kind.Section.Questions} | {kind.Section.Recall5:0.000} | {kind.Section.Mrr:0.000} |"));
        }

        md.AppendLine();

        var misses = Questions.Where(q => !q.Section.HitAt(RankingMetrics.Depth)).ToList();
        md.AppendLine(Inv($"## Section misses in the top {RankingMetrics.Depth} ({misses.Count})"));
        md.AppendLine();
        if (misses.Count == 0)
        {
            md.AppendLine("None.");
        }
        else
        {
            md.AppendLine("| ID | Question | Expected | Document found at | Top result |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (var q in misses)
            {
                var top = q.Retrieved.FirstOrDefault();
                var topText = top is null ? "-" : $"{top.Source}#{top.HeadingPath}";
                var documentRank = q.Document.FirstHitRank?.ToString(CultureInfo.InvariantCulture) ?? "-";
                md.AppendLine($"| {q.Id} | {Cell(q.Question)} | {Cell(string.Join("<br>", q.ExpectedSources))} | {documentRank} | {Cell(topText)} |");
            }
        }

        return md.ToString();
    }

    private static string MetricRow(string level, MetricSet m) =>
        Inv($"| {level} | {m.Recall1:0.000} | {m.Recall3:0.000} | {m.Recall5:0.000} | {m.Recall10:0.000} | {m.Mrr:0.000} | {m.Ndcg10:0.000} |");

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
