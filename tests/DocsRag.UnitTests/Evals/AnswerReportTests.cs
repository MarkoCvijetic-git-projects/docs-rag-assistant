using DocsRag.Application.Chat;
using DocsRag.Evals.Answers;

namespace DocsRag.UnitTests.Evals;

public class AnswerReportTests
{
    private static readonly AnswerRunInfo Run = new(
        DateTimeOffset.UnixEpoch, "abc", false, [new DatasetInfo("msdocs-qa-v1", new string('0', 64))], "chunks-v1", "vector",
        "answer.v1", "gpt-5.4-mini", "Low", "gpt-5.5", 100, 10, 200, 20, true, 1);

    [Fact]
    public void Refusal_CountsBothErrorTypesOverTheirOwnQuestions()
    {
        var metrics = RefusalMetrics.From(
        [
            Result("a1", shouldAnswer: true, AnswerOutcome.Answered),
            Result("a2", shouldAnswer: true, AnswerOutcome.Answered),
            Result("a3", shouldAnswer: true, AnswerOutcome.Refused),
            Result("u1", shouldAnswer: false, AnswerOutcome.Refused),
            Result("u2", shouldAnswer: false, AnswerOutcome.Answered),
        ]);

        Assert.Equal(new RefusalMetrics(5, 2, 1, 1, 1), metrics);
        Assert.Equal(0.6, metrics.Accuracy, 3);
        Assert.Equal(1.0 / 3, metrics.FalseRefusalRate, 3);
        Assert.Equal(0.5, metrics.UnwarrantedAnswerRate, 3);
    }

    [Fact]
    public void Judge_AveragesGivenScoresAndPoolsCitations()
    {
        var metrics = JudgeMetrics.From(
        [
            Result("a1", true, AnswerOutcome.Answered, new JudgeScores(5, 4, null, 3, 3, 3)),
            Result("a2", true, AnswerOutcome.Answered, new JudgeScores(3, 4, 2, 5, 1, 0)),
            Result("u1", false, AnswerOutcome.Refused),
        ]);

        Assert.Equal(2, metrics.Judged);
        Assert.Equal(4, metrics.Groundedness);
        Assert.Equal(2, metrics.Equivalence);
        Assert.Equal(4, metrics.CitationsChecked);
        Assert.Equal(0.75, metrics.CitationAccuracy);
    }

    [Fact]
    public void Markdown_ListsTheQuestionsThatWentWrong()
    {
        var report = AnswerReport.Create(Run,
        [
            Result("a1", true, AnswerOutcome.Refused),
            Result("u1", false, AnswerOutcome.Answered, answer: "Use rye | flour."),
            Result("a2", true, AnswerOutcome.Answered, new JudgeScores(1, 4, 3, 3, 2, 1)),
        ]);

        var md = report.ToMarkdown();

        Assert.Contains("## False refusals (1)", md, StringComparison.Ordinal);
        Assert.Contains("| a1 | Question a1 | Refused |", md, StringComparison.Ordinal);
        Assert.Contains("| u1 | Question u1 | Use rye \\| flour. |", md, StringComparison.Ordinal);
        Assert.Contains("## Low groundedness (≤ 2) (1)", md, StringComparison.Ordinal);
        Assert.Contains("| a2 | Question a2 | 1 of 2 supported: An answer [1]. |", md, StringComparison.Ordinal);
        Assert.Contains("\"verdict\": \"FalseRefusal\"", report.ToJson(), StringComparison.Ordinal);
    }

    private static AnswerQuestionResult Result(
        string id, bool shouldAnswer, AnswerOutcome outcome, JudgeScores? scores = null, string answer = "An answer [1].") =>
        new(id, $"Question {id}", [], shouldAnswer, outcome, answer, 1, AnswerUsage.None, 10, scores);
}
