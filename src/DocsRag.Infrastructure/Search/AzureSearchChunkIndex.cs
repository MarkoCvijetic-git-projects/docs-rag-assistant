using Azure.Core;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Models;
using DocsRag.Application.Ingestion;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// <see cref="IChunkIndex"/> on Azure AI Search.
/// </summary>
public sealed class AzureSearchChunkIndex : IChunkIndex
{
    /// <summary>
    /// Documents per upload request. The service accepts up to 1,000 documents and 16 MB per request; a chunk with a
    /// 1024-float vector is roughly 15 KB of JSON, so 100 stays well under the size limit.
    /// </summary>
    private const int UploadBatchSize = 100;

    private readonly SearchIndexClient _indexClient;
    private readonly SearchClient _searchClient;
    private readonly string _indexName;

    public AzureSearchChunkIndex(SearchIndexClient indexClient, string indexName = ChunkIndexSchema.DefaultIndexName)
    {
        _indexClient = indexClient ?? throw new ArgumentNullException(nameof(indexClient));
        _indexName = indexName;
        // The search client inherits the index client's options, including the camelCase serializer.
        _searchClient = indexClient.GetSearchClient(indexName);
    }

    /// <summary>
    /// Creates the adapter for an endpoint with an Entra ID credential. There are no API keys: the service has
    /// local auth disabled (NFR-3), and access is granted by RBAC roles (infra/modules/search.bicep).
    /// </summary>
    public static AzureSearchChunkIndex Create(Uri endpoint, TokenCredential credential, string indexName = ChunkIndexSchema.DefaultIndexName)
    {
        var options = new SearchClientOptions { Serializer = ChunkIndexSchema.Serializer };
        return new AzureSearchChunkIndex(new SearchIndexClient(endpoint, credential, options), indexName);
    }

    public async Task EnsureCreatedAsync(CancellationToken cancellationToken = default)
    {
        // Create-or-update makes this idempotent. A change the service cannot apply in place fails here with a clear
        // error, which is the signal to create the next index version instead.
        await _indexClient.CreateOrUpdateIndexAsync(ChunkIndexSchema.Build(_indexName), cancellationToken: cancellationToken);
    }

    public async Task DeleteIndexAsync(CancellationToken cancellationToken = default)
    {
        await _indexClient.DeleteIndexAsync(_indexName, cancellationToken);
    }

    public async Task UpsertAsync(IReadOnlyList<IndexedChunk> chunks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);

        // ThrowOnAnyError: a batch can partly succeed (each document has its own status). Without this flag a
        // failed document would be ignored silently and simply be missing from the index.
        var options = new IndexDocumentsOptions { ThrowOnAnyError = true };

        foreach (var batch in chunks.Select(ChunkSearchDocument.From).Chunk(UploadBatchSize))
        {
            // Upload replaces the whole document with the same key (unlike Merge, which updates given fields only),
            // so re-indexing a version leaves exactly the new content.
            await _searchClient.IndexDocumentsAsync(IndexDocumentsBatch.Upload(batch), options, cancellationToken);
        }
    }
}
