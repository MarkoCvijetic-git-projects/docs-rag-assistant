using DocsRag.Application.Retrieval;

namespace DocsRag.Evals.Answers;

/// <summary>What the judge sees: the question, the answer, the sources the answer was written from and the reference answer.</summary>
public sealed record JudgeInput(string Question, string Answer, IReadOnlyList<RetrievedChunk> Sources, string? ReferenceAnswer);

/// <summary>
/// Judge scores for one answer. Groundedness, relevance, equivalence and completeness are 1 to 5; null when the judge
/// gave no usable score. Citation counts are per <c>[n]</c> marker.
/// </summary>
public sealed record JudgeScores(
    double? Groundedness,
    double? Relevance,
    double? Equivalence,
    double? Completeness,
    int CitationsChecked,
    int CitationsSupported)
{
    public double? CitationAccuracy => CitationsChecked == 0 ? null : (double)CitationsSupported / CitationsChecked;
}

/// <summary>Scores an answer with an LLM judge. An interface, so the evaluator's logic is tested without a model.</summary>
public interface IAnswerJudge
{
    Task<JudgeScores> JudgeAsync(string questionId, JudgeInput input, CancellationToken cancellationToken = default);
}
