using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using DocsRag.Evals.Datasets;
using DocsRag.Evals.Retrieval;
using DocsRag.UnitTests.Chat;

namespace DocsRag.UnitTests.Evals;

public class RetrievalEvaluatorTests
{
    private static readonly EvalRecord Answerable = new(
        "msdocs-001", "How deep should the tree be?", ["caf/a.md#Networking"], "Flat.", [AccessGroups.Everyone], true, ["single-section"]);

    private static readonly EvalRecord Unanswerable = new(
        "unans-001", "Sourdough?", [], null, [AccessGroups.Everyone], false, ["out-of-domain"]);

    [Fact]
    public async Task ScoresAnswerableQuestionsAndSkipsUnanswerable()
    {
        var retriever = new FakeRetriever(
            Retrieved(RankingMetricsTests.Chunk("caf/b.md", "x")),
            Retrieved(RankingMetricsTests.Chunk("caf/a.md", "Networking")));
        var evaluator = new RetrievalEvaluator(retriever, new Dictionary<string, string> { [DocumentId.FromName("caf/a.md")] = "caf/a.md" });

        var results = await evaluator.RunAsync([Answerable, Unanswerable], cancellationToken: TestContext.Current.CancellationToken);

        var result = Assert.Single(results);
        Assert.Equal("msdocs-001", result.Id);
        Assert.Equal(2, result.Section.FirstHitRank);
        Assert.Equal("caf/a.md", result.Retrieved[1].Source);
        Assert.True(result.Retrieved[1].SectionHit);
        Assert.False(result.Retrieved[0].DocumentHit);
    }

    [Fact]
    public async Task AsksForTheTop10WithTheQuestionsGroups()
    {
        var retriever = new FakeRetriever();
        var evaluator = new RetrievalEvaluator(retriever, new Dictionary<string, string>());

        await evaluator.RunAsync([Answerable], cancellationToken: TestContext.Current.CancellationToken);

        var query = Assert.Single(retriever.Queries);
        Assert.Equal(Answerable.Question, query.Text);
        Assert.Equal(10, query.TopK);
        Assert.Equal([AccessGroups.Everyone], query.UserGroups);
    }

    [Fact]
    public async Task Report_ListsSectionMissesWithTheDocumentRank()
    {
        var retriever = new FakeRetriever(Retrieved(RankingMetricsTests.Chunk("caf/a.md", "Audit logging")));
        var evaluator = new RetrievalEvaluator(retriever, new Dictionary<string, string>());
        var results = await evaluator.RunAsync([Answerable], cancellationToken: TestContext.Current.CancellationToken);

        var report = RetrievalReport.Create(
            new RunInfo(DateTimeOffset.UnixEpoch, "abc", false, "msdocs-qa-v1", new string('0', 64), "chunks-v1", "fixed", "vector", 10, "model", 1024, 5, 1),
            results);

        Assert.Equal(1, report.Document.Recall1);
        Assert.Equal(0, report.Section.Recall10);
        Assert.Contains("| msdocs-001 | How deep should the tree be? | caf/a.md#Networking | 1 |", report.ToMarkdown(), StringComparison.Ordinal);
    }

    private static RetrievedChunk Retrieved(Chunk chunk) => new($"{chunk.DocumentId}_1_0", chunk, 1, 0.5);
}
