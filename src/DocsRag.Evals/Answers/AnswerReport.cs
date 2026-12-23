using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocsRag.Evals.Answers;

public sealed record DatasetInfo(string Name, string Sha256);

public sealed record AnswerRunInfo(
    DateTimeOffset StartedAt,
    string GitCommit,
    bool GitDirty,
    IReadOnlyList<DatasetInfo> Datasets,
    string Index,
    string Retriever,
    string PromptVersion,
    string ChatModel,
    string ReasoningEffort,
    string JudgeModel,
    long ChatInputTokens,
    long ChatOutputTokens,
    long JudgeInputTokens,
    long JudgeOutputTokens,
    bool ResponseCaching,
    double DurationSeconds);

public sealed record AnswerReport(
    AnswerRunInfo Run,
    RefusalMetrics Refusal,
    JudgeMetrics Judge,
    IReadOnlyList<AnswerQuestionResult> Questions)
{
    /// <summary>Answers at or below this groundedness are listed in the report: most of what they say isn't in the sources.</summary>
    public const double LowGroundedness = 2;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AnswerReport Create(AnswerRunInfo run, IReadOnlyList<AnswerQuestionResult> questions) =>
        new(run, RefusalMetrics.From(questions), JudgeMetrics.From(questions), questions);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static AnswerReport FromJson(string json) =>
        JsonSerializer.Deserialize<AnswerReport>(json, JsonOptions) ?? throw new JsonException("The report is empty.");

    public string ToMarkdown()
    {
        var md = new StringBuilder();
        var commit = Run.GitDirty ? $"{Run.GitCommit} (uncommitted changes)" : Run.GitCommit;
        var datasets = string.Join(", ", Run.Datasets.Select(d => $"{d.Name} (sha256 `{d.Sha256[..12]}`)"));

        md.AppendLine("# Answer quality eval");
        md.AppendLine();
        md.AppendLine("| Run | |");
        md.AppendLine("|---|---|");
        md.AppendLine(Inv($"| Date | {Run.StartedAt:yyyy-MM-dd HH:mm} UTC |"));
        md.AppendLine(Inv($"| Commit | `{commit}` |"));
        md.AppendLine(Inv($"| Datasets | {datasets}, {Refusal.Questions} questions |"));
        md.AppendLine(Inv($"| Index | {Run.Index} |"));
        md.AppendLine(Inv($"| Retriever | {Run.Retriever} |"));
        md.AppendLine(Inv($"| Prompt | {Run.PromptVersion} |"));
        md.AppendLine(Inv($"| Chat model | {Run.ChatModel}, reasoning effort {Run.ReasoningEffort} |"));
        md.AppendLine(Inv($"| Judge model | {Run.JudgeModel} (ADR-0008) |"));
        md.AppendLine(Inv($"| Chat tokens | {Run.ChatInputTokens:N0} in, {Run.ChatOutputTokens:N0} out |"));
        md.AppendLine(Inv($"| Judge tokens | {Run.JudgeInputTokens:N0} in, {Run.JudgeOutputTokens:N0} out |"));
        md.AppendLine(Inv($"| Response caching | {(Run.ResponseCaching ? "on: tokens count only responses that were not in the cache" : "off")} |"));
        md.AppendLine(Inv($"| Duration | {Run.DurationSeconds:0} s |"));
        md.AppendLine();

        md.AppendLine("## Refusal");
        md.AppendLine();
        md.AppendLine("| Accuracy | Answered | Refused | False refusals | Unwarranted answers |");
        md.AppendLine("|---|---|---|---|---|");
        md.AppendLine(Inv($"| {Refusal.Accuracy:0.000} | {Refusal.Answered} | {Refusal.Refused} | {Refusal.FalseRefusals} ({Refusal.FalseRefusalRate:0.0%} of answerable) | {Refusal.UnwarrantedAnswers} ({Refusal.UnwarrantedAnswerRate:0.0%} of unanswerable) |"));
        md.AppendLine();

        md.AppendLine("## Judge scores");
        md.AppendLine();
        md.AppendLine(Inv($"Over the {Judge.Judged} answerable questions that were answered. Scores are 1 to 5."));
        md.AppendLine();
        md.AppendLine("| Groundedness | Relevance | Equivalence | Completeness | Citation accuracy |");
        md.AppendLine("|---|---|---|---|---|");
        md.AppendLine(Inv($"| {Score(Judge.Groundedness)} | {Score(Judge.Relevance)} | {Score(Judge.Equivalence)} | {Score(Judge.Completeness)} | {Share(Judge.CitationAccuracy)} of {Judge.CitationsChecked} |"));
        md.AppendLine();

        AppendList(md, "False refusals", Questions.Where(q => q.Verdict == RefusalVerdict.FalseRefusal), q => q.Outcome.ToString());
        AppendList(md, "Unwarranted answers", Questions.Where(q => q.Verdict == RefusalVerdict.UnwarrantedAnswer), q => Cell(q.Answer));
        AppendList(
            md,
            Inv($"Low groundedness (≤ {LowGroundedness:0})"),
            Questions.Where(q => q.Scores?.Groundedness <= LowGroundedness),
            q => Inv($"{q.Scores!.Groundedness:0}: {Cell(q.Answer)}"));
        AppendList(
            md,
            "Unsupported citations",
            Questions.Where(q => q.Scores is { } s && s.CitationsSupported < s.CitationsChecked),
            q => Inv($"{q.Scores!.CitationsSupported} of {q.Scores.CitationsChecked} supported: {Cell(q.Answer)}"));

        return md.ToString();
    }

    private static void AppendList(StringBuilder md, string title, IEnumerable<AnswerQuestionResult> questions, Func<AnswerQuestionResult, string> detail)
    {
        var list = questions.ToList();
        md.AppendLine(Inv($"## {title} ({list.Count})"));
        md.AppendLine();
        if (list.Count == 0)
        {
            md.AppendLine("None.");
        }
        else
        {
            md.AppendLine("| ID | Question | Detail |");
            md.AppendLine("|---|---|---|");
            foreach (var q in list)
            {
                md.AppendLine($"| {q.Id} | {Cell(q.Question)} | {detail(q)} |");
            }
        }

        md.AppendLine();
    }

    private static string Score(double? value) => value is { } v ? v.ToString("0.00", CultureInfo.InvariantCulture) : "-";

    private static string Share(double? value) => value is { } v ? v.ToString("0.0%", CultureInfo.InvariantCulture) : "-";

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
