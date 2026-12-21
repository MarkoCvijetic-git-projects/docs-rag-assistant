using DocsRag.Application.Chat;
using DocsRag.Domain.Documents;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Datasets;
using DocsRag.UnitTests.Chat;

namespace DocsRag.UnitTests.Evals;

public class AnswerEvaluatorTests
{
    private static readonly EvalRecord Answerable = new(
        "msdocs-001", "How deep should the tree be?", ["caf/a.md#Networking"], "Flat, three to four levels.", [AccessGroups.Everyone], true, ["single-section"]);

    private static readonly EvalRecord Unanswerable = new(
        "unans-001", "Sourdough?", [], null, [AccessGroups.Everyone], false, ["out-of-domain"]);

    [Fact]
    public async Task JudgesAnAnswerWithTheSourcesItWasWrittenFrom()
    {
        var judge = new FakeJudge();
        var evaluator = Evaluator("Keep it flat [2].", judge, Sources.Chunk(0), Sources.Chunk(1, content: "Keep the hierarchy flat."));

        var result = Assert.Single(await evaluator.RunAsync([Answerable], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(RefusalVerdict.Answered, result.Verdict);
        Assert.Equal(1, result.Citations);
        var (id, input) = Assert.Single(judge.Calls);
        Assert.Equal("msdocs-001", id);
        Assert.Equal("Keep it flat [2].", input.Answer);
        Assert.Equal(Answerable.ReferenceAnswer, input.ReferenceAnswer);
        Assert.Equal(["doc-a_1_0", "doc-a_1_1"], input.Sources.Select(s => s.Id));
        Assert.Same(judge.Scores, result.Scores);
    }

    [Fact]
    public async Task ARefusalOfAnUnanswerableQuestionIsCorrectAndNotJudged()
    {
        var judge = new FakeJudge();
        var evaluator = Evaluator(AnswerPrompt.RefusalText, judge, Sources.Chunk(0));

        var result = Assert.Single(await evaluator.RunAsync([Unanswerable], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(AnswerOutcome.Refused, result.Outcome);
        Assert.Equal(RefusalVerdict.Refused, result.Verdict);
        Assert.Null(result.Scores);
        Assert.Empty(judge.Calls);
    }

    [Fact]
    public async Task ACitedAnswerToAnUnanswerableQuestionIsUnwarrantedAndNotJudged()
    {
        var judge = new FakeJudge();
        var evaluator = Evaluator("Use rye flour [1].", judge, Sources.Chunk(0));

        var result = Assert.Single(await evaluator.RunAsync([Unanswerable], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(RefusalVerdict.UnwarrantedAnswer, result.Verdict);
        Assert.Empty(judge.Calls);
    }

    [Fact]
    public async Task NoSourcesForAnAnswerableQuestionIsAFalseRefusal()
    {
        var evaluator = Evaluator("unused", new FakeJudge());

        var result = Assert.Single(await evaluator.RunAsync([Answerable], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(AnswerOutcome.NoSources, result.Outcome);
        Assert.Equal(RefusalVerdict.FalseRefusal, result.Verdict);
    }

    private static AnswerEvaluator Evaluator(string answer, FakeJudge judge, params Application.Retrieval.RetrievedChunk[] sources)
    {
        var retriever = new RecordingRetriever(new FakeRetriever(sources));
        var handler = new AskQuestionHandler(retriever, new FakeChatClient(answer), AnswerPrompt.Load(), new AnswerOptions());
        return new AnswerEvaluator(handler, retriever, judge);
    }

    private sealed class FakeJudge : IAnswerJudge
    {
        public JudgeScores Scores { get; } = new(5, 4, 4, 3, 1, 1);

        public List<(string Id, JudgeInput Input)> Calls { get; } = [];

        public Task<JudgeScores> JudgeAsync(string questionId, JudgeInput input, CancellationToken cancellationToken = default)
        {
            Calls.Add((questionId, input));
            return Task.FromResult(Scores);
        }
    }
}
