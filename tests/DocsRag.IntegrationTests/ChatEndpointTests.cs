using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace DocsRag.IntegrationTests;

public class ChatEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient CreateClient(string modelAnswer) => factory
        .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IRetriever>(new StubRetriever());
            services.AddSingleton<IChatClient>(new StubChatClient(modelAnswer));
        }))
        .CreateClient();

    [Fact]
    public async Task PostChat_ReturnsTheAnswerWithCitations()
    {
        using var client = CreateClient("A landing zone is the foundation of your Azure environment [1].");

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { question = "What is a landing zone?" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        Assert.Equal("A landing zone is the foundation of your Azure environment [1].", body.GetProperty("answer").GetString());
        Assert.True(body.GetProperty("answered").GetBoolean());
        var citation = Assert.Single(body.GetProperty("citations").EnumerateArray().ToList());
        Assert.Equal(1, citation.GetProperty("n").GetInt32());
        Assert.Equal("Landing zones", citation.GetProperty("title").GetString());
        Assert.Equal("Ready > Landing zone", citation.GetProperty("section").GetString());
        Assert.Equal("https://example.com/landing-zone", citation.GetProperty("url").GetString());
        Assert.Equal(1200, body.GetProperty("usage").GetProperty("inputTokens").GetInt64());
    }

    [Fact]
    public async Task PostChat_ReturnsAnsweredFalseForTheRefusal()
    {
        using var client = CreateClient("I don't have that information in the documentation.");

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { question = "What is the CEO's salary?" }, TestContext.Current.CancellationToken);

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        Assert.False(body.GetProperty("answered").GetBoolean());
        Assert.Empty(body.GetProperty("citations").EnumerateArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task PostChat_RejectsAnEmptyQuestionWithProblemDetails(string question)
    {
        using var client = CreateClient("unused");

        using var response = await client.PostAsJsonAsync("/api/chat", new { question }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PostChat_RejectsATooLongQuestion()
    {
        using var client = CreateClient("unused");

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { question = new string('a', 2001) }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed class StubRetriever : IRetriever
    {
        public string Name => "stub";

        public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<RetrievedChunk>>(
            [
                new RetrievedChunk(
                    "doc-a_1_0",
                    new Chunk
                    {
                        DocumentId = "doc-a",
                        Ordinal = 0,
                        Title = "Landing zones",
                        HeadingPath = "Ready > Landing zone",
                        Content = "A landing zone is the foundation of your Azure environment.",
                        TokenCount = 12,
                        SourceType = SourceType.Markdown,
                        SourceUrl = "https://example.com/landing-zone",
                    },
                    1,
                    0.9),
            ]);
    }

    private sealed class StubChatClient(string answer) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer))
            {
                Usage = new UsageDetails { InputTokenCount = 1200, OutputTokenCount = 40 },
            });

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
