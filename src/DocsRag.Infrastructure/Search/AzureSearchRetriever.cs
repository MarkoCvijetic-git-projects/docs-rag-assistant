using Azure.Core;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using DocsRag.Application.Retrieval;
using Microsoft.Extensions.AI;

namespace DocsRag.Infrastructure.Search;

public sealed class AzureSearchRetriever : IRetriever
{
    private static readonly string VectorField = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(nameof(ChunkSearchDocument.ContentVector));

    private readonly SearchClient _searchClient;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings;
    private readonly RetrievalOptions _options;

    public AzureSearchRetriever(
        SearchClient searchClient,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        RetrievalOptions options)
    {
        _searchClient = searchClient ?? throw new ArgumentNullException(nameof(searchClient));
        _embeddings = embeddings ?? throw new ArgumentNullException(nameof(embeddings));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public static AzureSearchRetriever Create(
        Uri endpoint,
        TokenCredential credential,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        RetrievalOptions options,
        string indexName = ChunkIndexSchema.DefaultIndexName)
    {
        var clientOptions = new SearchClientOptions { Serializer = ChunkIndexSchema.Serializer };
        return new AzureSearchRetriever(new SearchClient(endpoint, indexName, credential, clientOptions), embeddings, options);
    }

    public string Name => _options.Strategy.ToString().ToLowerInvariant();

    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var filter = AccessFilter.Build(query.UserGroups);

        var embeddings = await _embeddings.GenerateAsync(
            [query.Text],
            new EmbeddingGenerationOptions { Dimensions = ChunkIndexSchema.VectorDimensions },
            cancellationToken);

        var options = _options.Strategy switch
        {
            RetrievalStrategy.Vector => VectorSearchOptions(embeddings[0].Vector, query.TopK, filter),
            _ => throw new NotSupportedException($"Retrieval strategy {_options.Strategy} is not implemented yet."),
        };

        var response = await _searchClient.SearchAsync<ChunkSearchResult>(searchText: null, options, cancellationToken);

        var results = new List<RetrievedChunk>(query.TopK);
        await foreach (var hit in response.Value.GetResultsAsync().WithCancellation(cancellationToken))
        {
            results.Add(hit.Document.ToRetrievedChunk(hit.Score ?? 0));
        }

        return results;
    }

    public static SearchOptions VectorSearchOptions(ReadOnlyMemory<float> queryVector, int topK, string filter)
    {
        var options = new SearchOptions
        {
            Filter = filter,
            Size = topK,
            VectorSearch = new()
            {
                Queries =
                {
                    new VectorizedQuery(queryVector)
                    {
                        KNearestNeighborsCount = topK,
                        Fields = { VectorField },
                    },
                },
                FilterMode = VectorFilterMode.PreFilter,
            },
        };

        foreach (var field in ChunkSearchResult.SelectFields)
        {
            options.Select.Add(field);
        }

        return options;
    }
}
