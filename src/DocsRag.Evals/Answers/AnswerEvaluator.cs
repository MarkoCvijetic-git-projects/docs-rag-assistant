using System.Diagnostics;
using DocsRag.Application.Chat;
using DocsRag.Evals.Datasets;

namespace DocsRag.Evals.Answers;

/// <summary>Whether the assistant answered or refused, against whether it should have (SPEC §13.2, refusal accuracy).</summary>
public enum RefusalVerdict
{
    /// <summary>Should answer, and answered.</summary>
    Answered,

    /// <summary>Should refuse, and refused.</summary>
    Refused,

    /// <summary>Should answer, but refused: the user loses an answer the documents have.</summary>
    FalseRefusal,

    /// <summary>Should refuse, but answered: the answer can only come from the model, not the documents.</summary>
    UnwarrantedAnswer,
}

public sealed record AnswerQuestionResult(
    string Id,
    string Question,
    IReadOnlyList<string> Tags,
    bool ShouldAnswer,
    AnswerOutcome Outcome,
    string Answer,
    int Citations,
    AnswerUsage Usage,
    long LatencyMs,
    JudgeScores? Scores)
{
    public RefusalVerdict Verdict => (ShouldAnswer, Outcome == AnswerOutcome.Answered) switch
    {
        (true, true) => RefusalVerdict.Answered,
        (false, false) => RefusalVerdict.Refused,
        (true, false) => RefusalVerdict.FalseRefusal,
        (false, true) => RefusalVerdict.UnwarrantedAnswer,
    };
}

/// <summary>
/// Runs every question of the datasets through the same <see cref="AskQuestionHandler"/> as the API, then has the
/// judge score the answers that should have been given and were. Refusals are scored without a judge.
/// </summary>
public sealed class AnswerEvaluator(AskQuestionHandler handler, RecordingRetriever retriever, IAnswerJudge judge)
{
    public async Task<IReadOnlyList<AnswerQuestionResult>> RunAsync(
        IEnumerable<EvalRecord> records,
        Action<AnswerQuestionResult>? onResult = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<AnswerQuestionResult>();

        foreach (var record in records)
        {
            var stopwatch = Stopwatch.StartNew();
            var answer = await handler.HandleAsync(new AskQuestion(record.Question, record.UserGroups), cancellationToken);
            stopwatch.Stop();

            JudgeScores? scores = null;
            if (record.ShouldAnswer && answer.Answered)
            {
                var byId = retriever.Last.ToDictionary(r => r.Id);
                var sources = answer.SourceChunkIds.Select(id => byId[id]).ToList();
                scores = await judge.JudgeAsync(
                    record.Id,
                    new JudgeInput(record.Question, answer.Answer, sources, record.ReferenceAnswer),
                    cancellationToken);
            }

            var result = new AnswerQuestionResult(
                record.Id,
                record.Question,
                record.Tags,
                record.ShouldAnswer,
                answer.Outcome,
                answer.Answer,
                answer.Citations.Count,
                answer.Usage,
                stopwatch.ElapsedMilliseconds,
                scores);

            results.Add(result);
            onResult?.Invoke(result);
        }

        return results;
    }
}
