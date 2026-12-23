using DocsRag.Application.Chat;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Experiments;
using DocsRag.Evals.Retrieval;

namespace DocsRag.UnitTests.Evals;

public class ExperimentLogTests
{
    private static readonly string Sha = new('a', 64);

    [Fact]
    public void Row_HasTheMetricsOfBothReports()
    {
        var row = ExperimentLog.Row("Baseline | v1", Retrieval(), Answers(), 0.5m);

        Assert.Equal(
            "| 1970-01-01 | Baseline \\| v1 | `abc` | fixed-size; vector; answer.v1; gpt-5.4-mini (Low); judge gpt-5.5 "
            + "| 1.000 | 0.500 | 0.631 | 5.00 | 4.00 | - | 3.00 | 0.750 | 1.000 | 1,100 / 2,200 | $0.50 |",
            row);
    }

    [Fact]
    public void Row_WithoutCost_ShowsADash() =>
        Assert.EndsWith("| - |", ExperimentLog.Row("Baseline", Retrieval(), Answers(), null), StringComparison.Ordinal);

    [Fact]
    public void Row_IsTheSameAfterReadingTheReportsFromJson()
    {
        var retrieval = RetrievalReport.FromJson(Retrieval().ToJson());
        var answers = AnswerReport.FromJson(Answers().ToJson());

        Assert.Equal(
            ExperimentLog.Row("Baseline", Retrieval(), Answers(), null),
            ExperimentLog.Row("Baseline", retrieval, answers, null));
        Assert.Equal(RefusalVerdict.Answered, Assert.Single(answers.Questions).Verdict);
    }

    [Fact]
    public void Problems_NoneForRunsOfTheSameConfiguration() =>
        Assert.Empty(ExperimentLog.Problems(Retrieval(), Answers()));

    [Theory]
    [InlineData("other", "chunks-v1", "vector", false, "commit")]
    [InlineData("abc", "chunks-v2", "vector", false, "index")]
    [InlineData("abc", "chunks-v1", "hybrid", false, "retriever")]
    [InlineData("abc", "chunks-v1", "vector", true, "uncommitted")]
    public void Problems_NamesWhatDoesNotMatch(string commit, string index, string retriever, bool dirty, string expected)
    {
        var problem = Assert.Single(ExperimentLog.Problems(Retrieval(), Answers(commit, index, retriever, dirty)));

        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Problems_DifferentDatasetVersion() =>
        Assert.Contains("msdocs-qa-v1", Assert.Single(ExperimentLog.Problems(Retrieval(), Answers(sha: new string('b', 64)))), StringComparison.Ordinal);

    [Fact]
    public void Append_AddsRowsInOrderAboveTheMarker()
    {
        var document = $"|---|\n{ExperimentLog.EndMarker}\nrest";

        var result = ExperimentLog.Append(ExperimentLog.Append(document, "| 1 |"), "| 2 |");

        Assert.Equal($"|---|\n| 1 |\n| 2 |\n{ExperimentLog.EndMarker}\nrest", result);
    }

    [Fact]
    public void Append_WithoutTheMarker_Throws() =>
        Assert.Throws<InvalidOperationException>(() => ExperimentLog.Append("no table", "| 1 |"));

    private static RetrievalReport Retrieval() => RetrievalReport.Create(
        new RunInfo(DateTimeOffset.UnixEpoch, "abc", false, "msdocs-qa-v1", Sha, "chunks-v1", "fixed-size", "vector", 10, "embedding", 1024, 10, 1),
        [new QuestionResult("a1", "Question", ["table"], ["doc.md"], new QuestionScore(1, 1), new QuestionScore(2, 0.631), 5, [])]);

    private static AnswerReport Answers(
        string commit = "abc", string index = "chunks-v1", string retriever = "vector", bool dirty = false, string? sha = null) => AnswerReport.Create(
        new AnswerRunInfo(
            DateTimeOffset.UnixEpoch, commit, dirty, [new DatasetInfo("msdocs-qa-v1", sha ?? Sha)], index, retriever,
            "answer.v1", "gpt-5.4-mini", "Low", "gpt-5.5", 1000, 100, 2000, 200, false, 1),
        [new AnswerQuestionResult("a1", "Question", [], true, AnswerOutcome.Answered, "An answer [1].", 1, AnswerUsage.None, 10, new JudgeScores(5, 4, null, 3, 4, 3))]);
}
