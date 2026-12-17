using DocsRag.Application.Chat;

namespace DocsRag.SmokeTests;

[Trait("Category", "Smoke")]
public class EndToEndSmokeTests(SmokeCorpusFixture corpus) : IClassFixture<SmokeCorpusFixture>
{
    [Fact]
    public async Task Question_IsAnsweredFromTheRightDocumentWithACitation()
    {
        var handler = RequireAzure();

        var result = await handler.HandleAsync(
            new AskQuestion("How much is the weekly on-call allowance at Orbis Labs?", []),
            TestContext.Current.CancellationToken);

        Assert.True(result.Answered, $"Expected an answer, got {result.Outcome}: {result.Answer}");
        Assert.Contains("150", result.Answer, StringComparison.Ordinal);
        Assert.Contains(result.Citations, c => c.DocumentId == corpus.DocumentIds["orbis-on-call.md"]);
        Assert.All(result.Citations, c => Assert.Contains(c.DocumentId, corpus.DocumentIds.Values));
        Assert.Equal(0, result.UnknownCitationMarkers);
    }

    [Fact]
    public async Task QuestionFromAnotherDocument_CitesThatDocument()
    {
        var handler = RequireAzure();

        var result = await handler.HandleAsync(
            new AskQuestion("Within how many hours must a lost laptop be reported?", []),
            TestContext.Current.CancellationToken);

        Assert.True(result.Answered, $"Expected an answer, got {result.Outcome}: {result.Answer}");
        Assert.Contains("24", result.Answer, StringComparison.Ordinal);
        Assert.Contains(result.Citations, c => c.DocumentId == corpus.DocumentIds["orbis-equipment.md"]);
    }

    [Fact]
    public async Task QuestionWithoutAnAnswerInTheCorpus_IsRefused()
    {
        var handler = RequireAzure();

        var result = await handler.HandleAsync(
            new AskQuestion("How many weeks of parental leave do Orbis Labs employees get?", []),
            TestContext.Current.CancellationToken);

        Assert.False(result.Answered, $"Expected a refusal, got: {result.Answer}");
        Assert.Equal(AnswerPrompt.RefusalText, result.Answer);
        Assert.Empty(result.Citations);
    }

    private AskQuestionHandler RequireAzure()
    {
        Assert.SkipUnless(corpus.IsConfigured, SmokeSettings.SkipReason);
        return corpus.Handler!;
    }
}
