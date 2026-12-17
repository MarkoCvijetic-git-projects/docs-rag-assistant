using DocsRag.Application.Chat;
using Microsoft.Extensions.AI;

namespace DocsRag.UnitTests.Chat;

public class AskQuestionHandlerTests
{
    private const string Hr = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";

    private static readonly AnswerPrompt Prompt = AnswerPrompt.Load();

    private static AskQuestionHandler Handler(FakeRetriever retriever, FakeChatClient chat, AnswerOptions? options = null) =>
        new(retriever, chat, Prompt, options ?? new AnswerOptions());

    [Fact]
    public async Task HandleAsync_ReturnsTheAnswerWithCitationsAndUsage()
    {
        var retriever = new FakeRetriever(Sources.Chunk(0), Sources.Chunk(1, content: "Use management groups."));
        var chat = new FakeChatClient("Use management groups [2].");

        var result = await Handler(retriever, chat).HandleAsync(
            new AskQuestion("How do I organise subscriptions?", [Hr]), TestContext.Current.CancellationToken);

        Assert.True(result.Answered);
        Assert.Equal("Use management groups [2].", result.Answer);
        var citation = Assert.Single(result.Citations);
        Assert.Equal(2, citation.N);
        Assert.Equal("doc-a", citation.DocumentId);
        Assert.Equal(["doc-a_1_0", "doc-a_1_1"], result.SourceChunkIds);
        Assert.Equal(new AnswerUsage(1200, 80), result.Usage);
        Assert.Equal("answer.v1", result.PromptVersion);
    }

    [Fact]
    public async Task HandleAsync_SendsThePromptFileAsSystemMessageAndSourcesWithTheQuestion()
    {
        var retriever = new FakeRetriever(Sources.Chunk(0));
        var chat = new FakeChatClient("Answer [1].");

        await Handler(retriever, chat).HandleAsync(new AskQuestion("What is a landing zone?", []), TestContext.Current.CancellationToken);

        var (messages, options) = Assert.Single(chat.Calls);
        Assert.Equal(ChatRole.System, messages[0].Role);
        Assert.Equal(Prompt.Text, messages[0].Text);
        Assert.Equal(ChatRole.User, messages[1].Role);
        Assert.StartsWith("<sources>", messages[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("Question: What is a landing zone?", messages[1].Text, StringComparison.Ordinal);
        Assert.Equal(ReasoningEffort.Low, options?.Reasoning?.Effort);
        Assert.Equal(4096, options?.MaxOutputTokens);
    }

    [Fact]
    public async Task HandleAsync_PassesTopKAndTheUserGroupsToTheRetriever()
    {
        var retriever = new FakeRetriever(Sources.Chunk(0));

        await Handler(retriever, new FakeChatClient("A [1]."), new AnswerOptions { TopK = 3 })
            .HandleAsync(new AskQuestion("q", [Hr]), TestContext.Current.CancellationToken);

        var query = Assert.Single(retriever.Queries);
        Assert.Equal(3, query.TopK);
        Assert.Equal([Hr], query.UserGroups);
    }

    [Fact]
    public async Task HandleAsync_RefusesWithoutCallingTheModelWhenNothingIsRetrieved()
    {
        var chat = new FakeChatClient("unused");

        var result = await Handler(new FakeRetriever(), chat).HandleAsync(new AskQuestion("q", []), TestContext.Current.CancellationToken);

        Assert.False(result.Answered);
        Assert.Equal(AnswerOutcome.NoSources, result.Outcome);
        Assert.Equal(AnswerPrompt.RefusalText, result.Answer);
        Assert.Empty(chat.Calls);
    }

    [Fact]
    public async Task HandleAsync_ReportsTheModelsRefusal()
    {
        var result = await Handler(new FakeRetriever(Sources.Chunk(0)), new FakeChatClient(AnswerPrompt.RefusalText))
            .HandleAsync(new AskQuestion("What is the CEO's salary?", []), TestContext.Current.CancellationToken);

        Assert.False(result.Answered);
        Assert.Equal(AnswerOutcome.Refused, result.Outcome);
        Assert.Empty(result.Citations);
    }

    [Theory]
    [InlineData("Landing zones are great.")]
    [InlineData("Landing zones are great [7].")]
    public async Task HandleAsync_ReplacesAnAnswerWithoutValidCitationsWithTheRefusal(string modelAnswer)
    {
        var result = await Handler(new FakeRetriever(Sources.Chunk(0)), new FakeChatClient(modelAnswer))
            .HandleAsync(new AskQuestion("q", []), TestContext.Current.CancellationToken);

        Assert.False(result.Answered);
        Assert.Equal(AnswerOutcome.Uncited, result.Outcome);
        Assert.Equal(AnswerPrompt.RefusalText, result.Answer);
    }

    [Fact]
    public async Task HandleAsync_CountsMarkersThatPointToNoSource()
    {
        var result = await Handler(new FakeRetriever(Sources.Chunk(0)), new FakeChatClient("A [1]. B [4]."))
            .HandleAsync(new AskQuestion("q", []), TestContext.Current.CancellationToken);

        Assert.True(result.Answered);
        Assert.Equal("A [1]. B.", result.Answer);
        Assert.Equal(1, result.UnknownCitationMarkers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AskQuestion_RejectsAnEmptyQuestion(string question) =>
        Assert.ThrowsAny<ArgumentException>(() => new AskQuestion(question, []));

    [Fact]
    public void AskQuestion_RejectsATooLongQuestion() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new AskQuestion(new string('a', AskQuestion.MaxQuestionLength + 1), []));
}
