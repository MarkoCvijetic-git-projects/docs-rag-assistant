using DocsRag.Domain.Documents;
using DocsRag.Evals.Datasets;
using DocsRag.Evals.Retrieval;

namespace DocsRag.UnitTests.Evals;

public class RankingMetricsTests
{
    private const string Doc = "caf/a.md";
    private const string OtherDoc = "caf/b.md";

    [Fact]
    public void HitAtFirstRank_ScoresOne()
    {
        var score = Score([Chunk(Doc, "Networking"), Chunk(OtherDoc, "x")], [$"{Doc}#Networking"], MatchLevel.Section);

        Assert.Equal(1, score.FirstHitRank);
        Assert.True(score.HitAt(1));
        Assert.Equal(1, score.ReciprocalRank);
        Assert.Equal(1, score.Ndcg, 6);
    }

    [Fact]
    public void HitAtThirdRank_CountsFromRecallAt3()
    {
        var score = Score([Chunk(OtherDoc, "x"), Chunk(OtherDoc, "y"), Chunk(Doc, "Networking")], [$"{Doc}#Networking"], MatchLevel.Section);

        Assert.False(score.HitAt(1));
        Assert.True(score.HitAt(3));
        Assert.Equal(1.0 / 3, score.ReciprocalRank, 6);
        Assert.Equal(0.5, score.Ndcg, 6);
    }

    [Fact]
    public void NoHit_ScoresZero()
    {
        var score = Score([Chunk(OtherDoc, "x")], [$"{Doc}#Networking"], MatchLevel.Section);

        Assert.Null(score.FirstHitRank);
        Assert.False(score.HitAt(10));
        Assert.Equal(0, score.ReciprocalRank);
        Assert.Equal(0, score.Ndcg);
    }

    [Fact]
    public void RightDocumentWrongSection_HitsOnlyAtDocumentLevel()
    {
        IReadOnlyList<Chunk> ranked = [Chunk(Doc, "Audit logging")];
        string[] expected = [$"{Doc}#Networking"];

        Assert.Equal(1, Score(ranked, expected, MatchLevel.Document).FirstHitRank);
        Assert.Null(Score(ranked, expected, MatchLevel.Section).FirstHitRank);
    }

    [Fact]
    public void Subsection_MatchesItsParentLabel()
    {
        var score = Score([Chunk(Doc, "Sandbox > Networking > Peering")], [$"{Doc}#Sandbox > Networking"], MatchLevel.Section);

        Assert.Equal(1, score.FirstHitRank);
    }

    [Fact]
    public void SectionSplitIntoSeveralChunks_EarnsItsGainOnce()
    {
        var score = Score([Chunk(Doc, "Networking"), Chunk(Doc, "Networking")], [$"{Doc}#Networking"], MatchLevel.Section);

        Assert.Equal(1, score.Ndcg, 6);
    }

    [Fact]
    public void TwoExpectedSources_BothFound_NdcgComparesWithTheIdealOrder()
    {
        var score = Score(
            [Chunk(Doc, "A"), Chunk(OtherDoc, "x"), Chunk(Doc, "B")],
            [$"{Doc}#A", $"{Doc}#B"],
            MatchLevel.Section);

        var expected = (1 + (1 / Math.Log2(4))) / (1 + (1 / Math.Log2(3)));
        Assert.Equal(expected, score.Ndcg, 6);
    }

    [Fact]
    public void DocumentLevel_SourcesInTheSameDocumentCollapseIntoOne()
    {
        var score = Score([Chunk(Doc, "A")], [$"{Doc}#A", $"{Doc}#B"], MatchLevel.Document);

        Assert.Equal(1, score.Ndcg, 6);
    }

    [Fact]
    public void MetricSet_AveragesOverQuestions()
    {
        var set = MetricSet.From([new QuestionScore(1, 1), new QuestionScore(4, 0.4), new QuestionScore(null, 0)]);

        Assert.Equal(3, set.Questions);
        Assert.Equal(1.0 / 3, set.Recall1, 6);
        Assert.Equal(1.0 / 3, set.Recall3, 6);
        Assert.Equal(2.0 / 3, set.Recall5, 6);
        Assert.Equal((1 + 0.25) / 3, set.Mrr, 6);
        Assert.Equal(1.4 / 3, set.Ndcg10, 6);
    }

    private static QuestionScore Score(IReadOnlyList<Chunk> ranked, string[] expected, MatchLevel level) =>
        RankingMetrics.Score(ranked, expected.Select(ExpectedSource.Parse).ToList(), level);

    internal static Chunk Chunk(string corpusPath, string headingPath) => new()
    {
        DocumentId = DocumentId.FromName(corpusPath),
        Ordinal = 0,
        Title = corpusPath,
        HeadingPath = headingPath,
        Content = "text",
        TokenCount = 1,
        SourceType = SourceType.Markdown,
    };
}
