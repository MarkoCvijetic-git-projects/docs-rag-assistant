using DocsRag.Application.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;
using Microsoft.Extensions.AI.Evaluation.Reporting;

namespace DocsRag.Evals.Answers;

/// <summary>
/// Scores an answer with the evaluators of <c>Microsoft.Extensions.AI.Evaluation</c> and the judge model (ADR-0008).
/// Each question is one scenario run, so the library caches the judge's responses per question on disk.
/// </summary>
public sealed class LlmAnswerJudge(ReportingConfiguration reporting) : IAnswerJudge
{
    public static IEvaluator[] Evaluators() =>
    [
        new GroundednessEvaluator(),
        new RelevanceEvaluator(),
        new EquivalenceEvaluator(),
        new CompletenessEvaluator(),
        new CitationAccuracyEvaluator(),
    ];

    public async Task<JudgeScores> JudgeAsync(string questionId, JudgeInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        await using var run = await reporting.CreateScenarioRunAsync(questionId, cancellationToken: cancellationToken);

        var sources = input.Sources.Select(SourceText).ToList();
        List<EvaluationContext> context =
        [
            new GroundednessEvaluatorContext(string.Join("\n\n", sources)),
            new CitationSourcesContext(sources),
        ];
        if (input.ReferenceAnswer is { } reference)
        {
            context.Add(new EquivalenceEvaluatorContext(reference));
            context.Add(new CompletenessEvaluatorContext(reference));
        }

        var result = await run.EvaluateAsync(
            [new ChatMessage(ChatRole.User, input.Question)],
            new ChatResponse(new ChatMessage(ChatRole.Assistant, input.Answer)),
            context,
            cancellationToken);

        // An unreadable citation verdict leaves the answer out of citation accuracy rather than counting it as unsupported.
        var supported = Score(result, CitationAccuracyEvaluator.SupportedMetricName);
        var checkedCount = supported is null ? 0 : Score(result, CitationAccuracyEvaluator.CheckedMetricName) ?? 0;

        return new JudgeScores(
            Score(result, GroundednessEvaluator.GroundednessMetricName),
            Score(result, RelevanceEvaluator.RelevanceMetricName),
            Score(result, EquivalenceEvaluator.EquivalenceMetricName),
            Score(result, CompletenessEvaluator.CompletenessMetricName),
            (int)checkedCount,
            (int)(supported ?? 0));
    }

    /// <summary>How a source appears to the judge: where it is from, then its text.</summary>
    public static string SourceText(RetrievedChunk source) =>
        $"{source.Chunk.Title} > {source.Chunk.HeadingPath}\n{source.Chunk.Content}";

    private static double? Score(EvaluationResult result, string metricName) =>
        result.TryGet<NumericMetric>(metricName, out var metric) ? metric.Value : null;
}
