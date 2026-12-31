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

    /// <summary>The service limit. These actions carry only a key and a flag, so the size of the request is no concern.</summary>
    private const int SwitchBatchSize = 1000;

    private const string IdField = "id";
    private const string IsActiveField = "isActive";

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

    public async Task<IReadOnlyList<string>> FindKeysAsync(string documentId, int maxVersion, CancellationToken cancellationToken = default)
    {
        // SearchFilter quotes the values, so an ID can't change the filter.
        var options = new SearchOptions
        {
            Filter = SearchFilter.Create($"documentId eq {documentId} and version le {maxVersion}"),
            Select = { IdField },
        };

        // Without Size the client follows the result pages until the end.
        var response = await _searchClient.SearchAsync<SearchDocument>(searchText: null, options, cancellationToken);
        var keys = new List<string>();
        await foreach (var hit in response.Value.GetResultsAsync().WithCancellation(cancellationToken))
        {
            keys.Add(hit.Document.GetString(IdField));
        }

        return keys;
    }

    public async Task SwitchAsync(
        IReadOnlyCollection<string> activate, IReadOnlyCollection<string> delete, CancellationToken cancellationToken = default)
    {
        foreach (var batch in SwitchActions(activate, delete).Chunk(SwitchBatchSize))
        {
            await _searchClient.IndexDocumentsAsync(
                IndexDocumentsBatch.Create(batch), new IndexDocumentsOptions { ThrowOnAnyError = true }, cancellationToken);
        }
    }

    /// <summary>
    /// Deletes come first. A document of up to about 500 chunks per version fits in one request, so the change is
    /// practically instant. A larger one has no chunks for a moment, which is better than answers from two versions.
    /// </summary>
    public static IEnumerable<IndexDocumentsAction<SearchDocument>> SwitchActions(IEnumerable<string> activate, IEnumerable<string> delete) =>
        delete.Select(key => IndexDocumentsAction.Delete(new SearchDocument { [IdField] = key }))
            // Merge changes only the given field, and fails when the chunk is gone. MergeOrUpload would create an empty one.
            .Concat(activate.Select(key => IndexDocumentsAction.Merge(new SearchDocument { [IdField] = key, [IsActiveField] = true })));
}
