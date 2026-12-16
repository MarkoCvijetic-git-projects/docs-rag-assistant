using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Search.Documents;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Search;
using Microsoft.Extensions.AI;

namespace DocsRag.UnitTests.Retrieval;

/// <summary>
/// Runs the retriever against a fake HTTP endpoint: the real Azure SDK builds the real request, and the test reads
/// the JSON that would go to Azure AI Search. That checks what matters on the wire (filter, k, pre-filter, selected
/// fields) without a search service.
/// </summary>
public class AzureSearchRetrieverTests
{
    private const string Hr = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";

    private const string SearchResponse = """
        {
          "value": [
            { "@search.score": 0.91, "id": "doc-a_1_3", "documentId": "doc-a", "version": 1, "title": "Handbook",
              "headingPath": "Leave > Annual leave", "content": "25 days.", "sourceType": "markdown",
              "page": null, "ordinal": 3, "sourceUrl": "https://example.com/a", "tokenCount": 4 },
            { "@search.score": 0.74, "id": "doc-b_2_0", "documentId": "doc-b", "version": 2, "title": "Pay",
              "headingPath": "", "content": "Paid monthly.", "sourceType": "markdown",
              "page": null, "ordinal": 0, "sourceUrl": null, "tokenCount": 3 }
          ]
        }
        """;

    private readonly CapturingHandler _http = new(SearchResponse);
    private readonly RecordingEmbeddingGenerator _embeddings = new();

    private AzureSearchRetriever CreateRetriever()
    {
        var options = new SearchClientOptions
        {
            Serializer = ChunkIndexSchema.Serializer,
            Transport = new HttpClientTransport(_http),
            Retry = { MaxRetries = 0 },
        };
        var credential = DelegatedTokenCredential.Create((_, _) => new AccessToken("test-token", DateTimeOffset.MaxValue));
        var client = new SearchClient(new Uri("https://test.search.windows.net"), "chunks-v1", credential, options);

        return new AzureSearchRetriever(client, _embeddings, new RetrievalOptions());
    }

    private JsonElement RequestBody => JsonDocument.Parse(Assert.Single(_http.RequestBodies)).RootElement;

    [Fact]
    public async Task RetrieveAsync_SendsAPreFilteredVectorQueryForTopK()
    {
        await CreateRetriever().RetrieveAsync(new RetrievalQuery("How many days of leave?", [Hr], topK: 3), TestContext.Current.CancellationToken);

        var body = RequestBody;
        var vectorQuery = Assert.Single(body.GetProperty("vectorQueries").EnumerateArray().ToList());

        Assert.Equal(3, body.GetProperty("top").GetInt32());
        Assert.Equal(3, vectorQuery.GetProperty("k").GetInt32());
        Assert.Equal("contentVector", vectorQuery.GetProperty("fields").GetString());
        Assert.Equal(1024, vectorQuery.GetProperty("vector").GetArrayLength());
        Assert.Equal("preFilter", body.GetProperty("vectorFilterMode").GetString());
        Assert.False(body.TryGetProperty("search", out _)); // pure vector search: no keyword query
    }

    [Fact]
    public async Task RetrieveAsync_AlwaysFiltersOnActiveChunksAndTheUsersGroups()
    {
        await CreateRetriever().RetrieveAsync(new RetrievalQuery("question", [Hr]), TestContext.Current.CancellationToken);

        Assert.Equal(
            $"isActive eq true and allowedGroups/any(g: search.in(g, '{Hr},everyone', ','))",
            RequestBody.GetProperty("filter").GetString());
    }

    [Fact]
    public async Task RetrieveAsync_DoesNotAskForTheVectorOrTheGroups()
    {
        await CreateRetriever().RetrieveAsync(new RetrievalQuery("question", []), TestContext.Current.CancellationToken);

        var select = RequestBody.GetProperty("select").GetString()!.Split(',');

        Assert.Contains("content", select);
        Assert.Contains("tokenCount", select);
        Assert.DoesNotContain("contentVector", select);
        Assert.DoesNotContain("allowedGroups", select);
    }

    [Fact]
    public async Task RetrieveAsync_EmbedsTheQuestionWithTheIndexDimensions()
    {
        await CreateRetriever().RetrieveAsync(new RetrievalQuery("How many days of leave?", []), TestContext.Current.CancellationToken);

        var call = Assert.Single(_embeddings.Calls);
        Assert.Equal(["How many days of leave?"], call.Inputs);
        Assert.Equal(ChunkIndexSchema.VectorDimensions, call.Options?.Dimensions);
    }

    [Fact]
    public async Task RetrieveAsync_MapsResultsInOrderWithScores()
    {
        var results = await CreateRetriever().RetrieveAsync(new RetrievalQuery("question", []), TestContext.Current.CancellationToken);

        Assert.Equal(["doc-a_1_3", "doc-b_2_0"], results.Select(r => r.Id));
        Assert.Equal([0.91, 0.74], results.Select(r => r.Score));

        var first = results[0];
        Assert.Equal(1, first.Version);
        Assert.Equal("doc-a", first.Chunk.DocumentId);
        Assert.Equal(3, first.Chunk.Ordinal);
        Assert.Equal("Handbook", first.Chunk.Title);
        Assert.Equal("Leave > Annual leave", first.Chunk.HeadingPath);
        Assert.Equal("25 days.", first.Chunk.Content);
        Assert.Equal(4, first.Chunk.TokenCount);
        Assert.Equal(SourceType.Markdown, first.Chunk.SourceType);
        Assert.Equal("https://example.com/a", first.Chunk.SourceUrl);
        Assert.Null(results[1].Chunk.SourceUrl);
    }

    [Fact]
    public async Task RetrieveAsync_InvalidGroup_FailsBeforeAnyCall()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateRetriever().RetrieveAsync(new RetrievalQuery("question", ["not-a-group"]), TestContext.Current.CancellationToken));

        Assert.Empty(_embeddings.Calls); // no billed embedding call
        Assert.Empty(_http.RequestBodies);
    }

    [Fact]
    public void Name_IsTheStrategy()
    {
        Assert.Equal("vector", CreateRetriever().Name);
    }

    [Theory]
    [InlineData("", 5)]
    [InlineData("question", 0)]
    [InlineData("question", RetrievalQuery.MaxTopK + 1)]
    public void RetrievalQuery_InvalidInput_Throws(string text, int topK)
    {
        Assert.ThrowsAny<ArgumentException>(() => new RetrievalQuery(text, [], topK));
    }

    /// <summary>Stands in for the network: records request bodies and returns a fixed response.</summary>
    private sealed class CapturingHandler(string responseJson) : HttpMessageHandler
    {
        public List<string> RequestBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class RecordingEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<(IReadOnlyList<string> Inputs, EmbeddingGenerationOptions? Options)> Calls { get; } = [];

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var inputs = values.ToList();
            Calls.Add((inputs, options));
            var vectors = inputs.Select(_ => new Embedding<float>(new float[options?.Dimensions ?? 1024]));
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(vectors));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
