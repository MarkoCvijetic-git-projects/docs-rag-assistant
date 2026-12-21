namespace DocsRag.Evals.Answers;

/// <summary>
/// Refusal accuracy with both error types (SPEC §13.2). False refusals are counted over the answerable questions,
/// unwarranted answers over the unanswerable ones, so each rate reads as "how often this goes wrong".
/// </summary>
public sealed record RefusalMetrics(int Questions, int Answered, int Refused, int FalseRefusals, int UnwarrantedAnswers)
{
    public double Accuracy => Questions == 0 ? 0 : (double)(Answered + Refused) / Questions;

    public double FalseRefusalRate => Rate(FalseRefusals, Answered + FalseRefusals);

    public double UnwarrantedAnswerRate => Rate(UnwarrantedAnswers, Refused + UnwarrantedAnswers);

    public static RefusalMetrics From(IReadOnlyCollection<AnswerQuestionResult> results) => new(
        results.Count,
        results.Count(r => r.Verdict == RefusalVerdict.Answered),
        results.Count(r => r.Verdict == RefusalVerdict.Refused),
        results.Count(r => r.Verdict == RefusalVerdict.FalseRefusal),
        results.Count(r => r.Verdict == RefusalVerdict.UnwarrantedAnswer));

    private static double Rate(int errors, int total) => total == 0 ? 0 : (double)errors / total;
}

/// <summary>
/// Judge averages over the judged answers. Scores are 1 to 5. Citation accuracy is the share of all checked
/// citations that the cited source supports, so an answer with ten citations weighs more than one with a single citation.
/// </summary>
public sealed record JudgeMetrics(
    int Judged,
    double? Groundedness,
    double? Relevance,
    double? Equivalence,
    double? Completeness,
    int CitationsChecked,
    double? CitationAccuracy)
{
    public static JudgeMetrics From(IReadOnlyCollection<AnswerQuestionResult> results)
    {
        var scores = results.Select(r => r.Scores).OfType<JudgeScores>().ToList();
        var citationsChecked = scores.Sum(s => s.CitationsChecked);

        return new JudgeMetrics(
            scores.Count,
            Average(scores.Select(s => s.Groundedness)),
            Average(scores.Select(s => s.Relevance)),
            Average(scores.Select(s => s.Equivalence)),
            Average(scores.Select(s => s.Completeness)),
            citationsChecked,
            citationsChecked == 0 ? null : (double)scores.Sum(s => s.CitationsSupported) / citationsChecked);
    }

    // Averages only the scores the judge gave: a missing score is not a zero.
    private static double? Average(IEnumerable<double?> values)
    {
        var given = values.OfType<double>().ToList();
        return given.Count == 0 ? null : given.Average();
    }
}
