using DocsRag.Evals.Answers;
using DocsRag.UnitTests.Chat;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;

namespace DocsRag.UnitTests.Evals;

public class CitationAccuracyTests
{
    [Fact]
    public void Extract_PairsEachSentenceWithEveryMarkerItCarries()
    {
        var claims = CitedClaims.Extract("Keep it flat [1][2]. Use policy at the root [3]. No citation here.");

        Assert.Equal(
            [new CitedClaim("Keep it flat.", 1), new CitedClaim("Keep it flat.", 2), new CitedClaim("Use policy at the root.", 3)],
            claims);
    }

    [Fact]
    public void Extract_HandlesMarkersAfterThePeriodAndLineBreaks()
    {
        var claims = CitedClaims.Extract("- First point.[1]\n- Second point [2]");

        Assert.Equal([new CitedClaim("- First point.", 1), new CitedClaim("- Second point", 2)], claims);
    }

    [Theory]
    [InlineData("""{"results":[{"claim":1,"supported":true},{"claim":2,"supported":false}]}""", 1)]
    [InlineData("""Here you go: {"results":[{"claim":1,"supported":true},{"claim":2,"supported":true}]}""", 2)]
    [InlineData("""{"results":[{"claim":1,"supported":true},{"claim":1,"supported":true},{"claim":9,"supported":true}]}""", 1)]
    [InlineData("I think both are fine.", null)]
    [InlineData("""{"verdict":"yes"}""", null)]
    public void ParseSupported_CountsDistinctKnownClaims(string reply, int? expected)
    {
        Assert.Equal(expected, CitationAccuracyEvaluator.ParseSupported(reply, claimCount: 2));
    }

    [Fact]
    public async Task Evaluate_SendsOnlyTheCitedSourcesAndCountsTheVerdicts()
    {
        var judge = new FakeChatClient("""{"results":[{"claim":1,"supported":true},{"claim":2,"supported":false}]}""");

        var result = await new CitationAccuracyEvaluator().EvaluateAsync(
            [new ChatMessage(ChatRole.User, "How deep?")],
            new ChatResponse(new ChatMessage(ChatRole.Assistant, "Keep it flat [1]. Mirror the org chart [3].")),
            new ChatConfiguration(judge),
            [new CitationSourcesContext(["Keep the hierarchy flat.", "Unrelated.", "Don't mirror the org chart."])],
            TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Get<NumericMetric>(CitationAccuracyEvaluator.CheckedMetricName).Value);
        Assert.Equal(1, result.Get<NumericMetric>(CitationAccuracyEvaluator.SupportedMetricName).Value);
        var prompt = Assert.Single(judge.Calls).Messages[1].Text;
        Assert.Contains("<source id=\"1\">", prompt, StringComparison.Ordinal);
        Assert.Contains("<source id=\"3\">", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Unrelated.", prompt, StringComparison.Ordinal);
        Assert.Contains("2. (cites source 3) Mirror the org chart.", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Evaluate_WithoutCitationsDoesNotCallTheJudge()
    {
        var judge = new FakeChatClient("unused");

        var result = await new CitationAccuracyEvaluator().EvaluateAsync(
            [new ChatMessage(ChatRole.User, "How deep?")],
            new ChatResponse(new ChatMessage(ChatRole.Assistant, "Keep it flat.")),
            new ChatConfiguration(judge),
            [new CitationSourcesContext(["Keep the hierarchy flat."])],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Get<NumericMetric>(CitationAccuracyEvaluator.CheckedMetricName).Value);
        Assert.Empty(judge.Calls);
    }
}
