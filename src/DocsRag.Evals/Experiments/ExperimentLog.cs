using System.Globalization;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Retrieval;

namespace DocsRag.Evals.Experiments;

/// <summary>
/// The results table in <c>docs/evals/README.md</c>: one row per experiment, built from the reports of a
/// <c>retrieval</c> and an <c>answers</c> run (SPEC §13.3). Rows are only added, never changed.
/// </summary>
public static class ExperimentLog
{
    /// <summary>New rows go directly above this line of the document.</summary>
    public const string EndMarker = "<!-- experiments:end -->";

    /// <summary>Why the two reports can't share a row; empty when they can.</summary>
    public static IReadOnlyList<string> Problems(RetrievalReport retrieval, AnswerReport answers)
    {
        ArgumentNullException.ThrowIfNull(retrieval);
        ArgumentNullException.ThrowIfNull(answers);

        var problems = new List<string>();
        if (retrieval.Run.GitDirty || answers.Run.GitDirty)
        {
            problems.Add("A run had uncommitted changes, so its commit doesn't reproduce it.");
        }

        Same("commit", retrieval.Run.GitCommit, answers.Run.GitCommit);
        Same("index", retrieval.Run.Index, answers.Run.Index);
        Same("retriever", retrieval.Run.Retriever, answers.Run.Retriever);

        if (!answers.Run.Datasets.Any(d => d.Sha256 == retrieval.Run.DatasetSha256))
        {
            problems.Add($"The answers run didn't use the retrieval run's version of {retrieval.Run.Dataset}.");
        }

        return problems;

        void Same(string what, string left, string right)
        {
            if (left != right)
            {
                problems.Add($"Different {what}: retrieval '{left}', answers '{right}'.");
            }
        }
    }

    public static string Row(string name, RetrievalReport retrieval, AnswerReport answers, decimal? costUsd)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(retrieval);
        ArgumentNullException.ThrowIfNull(answers);

        var run = answers.Run;
        string[] cells =
        [
            Inv($"{run.StartedAt:yyyy-MM-dd}"),
            name,
            $"`{run.GitCommit}`",
            $"{retrieval.Run.Chunker}; {run.Retriever}; {run.PromptVersion}; {run.ChatModel} ({run.ReasoningEffort}); judge {run.JudgeModel}",
            Inv($"{retrieval.Section.Recall5:0.000}"),
            Inv($"{retrieval.Section.Mrr:0.000}"),
            Inv($"{retrieval.Section.Ndcg10:0.000}"),
            Number(answers.Judge.Groundedness, "0.00"),
            Number(answers.Judge.Relevance, "0.00"),
            Number(answers.Judge.Equivalence, "0.00"),
            Number(answers.Judge.Completeness, "0.00"),
            Number(answers.Judge.CitationAccuracy, "0.000"),
            Inv($"{answers.Refusal.Accuracy:0.000}"),
            Inv($"{run.ChatInputTokens + run.ChatOutputTokens:N0} / {run.JudgeInputTokens + run.JudgeOutputTokens:N0}"),
            costUsd is { } cost ? Inv($"${cost:0.00}") : "-",
        ];

        return $"| {string.Join(" | ", cells.Select(Cell))} |";
    }

    /// <summary>Adds the row at the end of the table.</summary>
    public static string Append(string document, string row)
    {
        ArgumentNullException.ThrowIfNull(document);

        var end = document.IndexOf(EndMarker, StringComparison.Ordinal);
        return end >= 0
            ? document.Insert(end, row + "\n")
            : throw new InvalidOperationException($"The document has no '{EndMarker}' line to add the row above.");
    }

    // A score the judge never gave is "-", not 0.
    private static string Number(double? value, string format) => value?.ToString(format, CultureInfo.InvariantCulture) ?? "-";

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
