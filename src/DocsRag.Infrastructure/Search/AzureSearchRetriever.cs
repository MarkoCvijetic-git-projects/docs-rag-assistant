using Azure.Core;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using DocsRag.Application.Retrieval;
using Microsoft.Extensions.AI;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// <see cref="IRetriever"/> on Azure AI Search. The strategy comes from <see cref="RetrievalOptions"/>; M1 has only
/// <see cref="RetrievalStrategy.Vector"/>.
/// </summary>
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

    /// <summary>Creates the retriever for an endpoint with an Entra ID credential (no API keys, NFR-3).</summary>
    public static AzureSearchRetriever Create(
        Uri endpoint,
        TokenCredential credential,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        RetrievalOptions options,
        string indexName = ChunkIndexSchema.DefaultIndexName)
    {
        // Same camelCase serializer as indexing, so result fields map back onto the same property names.
        var clientOptions = new SearchClientOptions { Serializer = ChunkIndexSchema.Serializer };
        return new AzureSearchRetriever(new SearchClient(endpoint, indexName, credential, clientOptions), embeddings, options);
    }

    // "vector" for RetrievalStrategy.Vector: the name SPEC §10.1 uses and evals record.
    public string Name => _options.Strategy.ToString().ToLowerInvariant();

    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Build the filter first: invalid groups fail before any (billed) embedding call.
        var filter = AccessFilter.Build(query.UserGroups);

        // 1. Embed the question with the same model and dimensions as the chunks. Vectors from a different model or
        //    of a different length are not comparable: the index rejects the latter, and the former gives nonsense.
        var embeddings = await _embeddings.GenerateAsync(
            [query.Text],
            new EmbeddingGenerationOptions { Dimensions = ChunkIndexSchema.VectorDimensions },
            cancellationToken);

        // 2. Search.
        var options = _options.Strategy switch
        {
            RetrievalStrategy.Vector => VectorSearchOptions(embeddings[0].Vector, query.TopK, filter),
            _ => throw new NotSupportedException($"Retrieval strategy {_options.Strategy} is not implemented yet."),
        };

        var response = await _searchClient.SearchAsync<ChunkSearchResult>(searchText: null, options, cancellationToken);

        // 3. Map. Results come back best first; the order is kept.
        var results = new List<RetrievedChunk>(query.TopK);
        await foreach (var hit in response.Value.GetResultsAsync().WithCancellation(cancellationToken))
        {
            results.Add(hit.Document.ToRetrievedChunk(hit.Score ?? 0));
        }

        return results;
    }

    /// <summary>The search request of the <c>vector</c> strategy: k-NN on <c>contentVector</c>, filtered first.</summary>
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
                // Pre-filter: the nearest neighbours are searched only among chunks the user may see.
                // With post-filter, the k nearest chunks overall are found first and then filtered: if most of them
                // belong to documents the user cannot see, fewer than k (or zero) results remain, although relevant
                // allowed chunks exist further down. Pre-filter always fills k from what the user is allowed to see.
                FilterMode = VectorFilterMode.PreFilter,
            },
        };

        // Only the fields that are read back: no vector, no allowedGroups.
        foreach (var field in ChunkSearchResult.SelectFields)
        {
            options.Select.Add(field);
        }

        return options;
    }
}
