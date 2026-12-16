using System.Text.Json;
using Azure.Core.Serialization;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// Definition of the chunk index (SPEC §8.1), built from <see cref="ChunkSearchDocument"/>.
/// </summary>
public static class ChunkIndexSchema
{
    /// <summary>
    /// Current index name. The name carries a version: a change the service cannot apply in place (a new field type,
    /// analyzer, vector size or embedding model) creates <c>chunks-v2</c>, followed by a full re-index.
    /// </summary>
    public const string DefaultIndexName = "chunks-v1";

    /// <summary>Vector length, from ADR-0005. Must equal <c>IngestionOptions.EmbeddingDimensions</c>.</summary>
    public const int VectorDimensions = 1024;

    public const string VectorProfile = "vector-hnsw";
    private const string VectorAlgorithm = "hnsw-cosine";

    /// <summary>
    /// camelCase JSON (<c>DocumentId</c> → <c>documentId</c>), the naming SPEC §8.1 uses. The same serializer must be
    /// used to build the fields and to upload documents, or the uploaded names would not match the index fields.
    /// </summary>
    public static ObjectSerializer Serializer { get; } = new JsonObjectSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public static SearchIndex Build(string indexName = DefaultIndexName)
    {
        ArgumentException.ThrowIfNullOrEmpty(indexName);

        return new SearchIndex(indexName)
        {
            Fields = new FieldBuilder { Serializer = Serializer }.Build(typeof(ChunkSearchDocument)),

            VectorSearch = new VectorSearch
            {
                // HNSW: an approximate nearest-neighbour graph. Much faster than comparing the query with every vector
                // (exhaustive k-NN), at the cost of occasionally missing a true neighbour.
                // Cosine: embeddings from OpenAI models are normalized, so cosine similarity is the natural metric.
                Algorithms =
                {
                    new HnswAlgorithmConfiguration(VectorAlgorithm)
                    {
                        Parameters = new HnswParameters { Metric = VectorSearchAlgorithmMetric.Cosine },
                    },
                },
                // A profile ties a vector field to an algorithm, so several fields could share or differ in settings.
                Profiles = { new VectorSearchProfile(VectorProfile, VectorAlgorithm) },
            },

            // No semantic configuration yet: the semantic ranker is not available on the Free tier used in M1.
            // It is added in M4 together with the move to Basic; adding one is an in-place index update.
        };
    }
}
