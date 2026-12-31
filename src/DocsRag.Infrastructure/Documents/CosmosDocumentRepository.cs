using System.Net;
using System.Runtime.CompilerServices;
using DocsRag.Application.Documents;
using DocsRag.Domain.Documents;
using Microsoft.Azure.Cosmos;

namespace DocsRag.Infrastructure.Documents;

/// <summary>
/// <see cref="IDocumentRepository"/> on Cosmos DB (ADR-0004). The document's ID is also its partition key, so reading
/// and writing one document is a point operation. Only the list reads across partitions.
/// The client must use <see cref="DocumentItem.Serializer"/>.
/// </summary>
public sealed class CosmosDocumentRepository(Container container) : IDocumentRepository
{
    public async Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await container.ReadItemAsync<DocumentItem>(id, new PartitionKey(id), cancellationToken: cancellationToken);
            return new StoredDocument(response.Resource.ToDocument(), response.ETag);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<DocumentPage> ListAsync(
        IReadOnlyList<string> userGroups,
        DocumentStatus? status,
        int limit,
        string? continuationToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userGroups);

        var query = new QueryDefinition(
                "SELECT * FROM c WHERE c.type = 'document' "
                + "AND EXISTS(SELECT VALUE g FROM g IN c.allowedGroups WHERE ARRAY_CONTAINS(@groups, g)) "
                + (status is null ? string.Empty : "AND c.status = @status ")
                + "ORDER BY c.createdAt DESC")
            // Groups are stored in lower case, and the comparison in the query is case-sensitive.
            .WithParameter("@groups", userGroups.Append(AccessGroups.Everyone).Select(g => g.ToLowerInvariant()).Distinct().ToArray());
        if (status is { } wanted)
        {
            query = query.WithParameter("@status", wanted.ToString());
        }

        try
        {
            using var pages = container.GetItemQueryIterator<DocumentItem>(
                query, continuationToken, new QueryRequestOptions { MaxItemCount = limit });

            // Cosmos DB may return an empty page although more results follow, so read on until there is something to show.
            while (pages.HasMoreResults)
            {
                var page = await pages.ReadNextAsync(cancellationToken);
                if (page.Count > 0 || page.ContinuationToken is null)
                {
                    return new DocumentPage([.. page.Select(item => item.ToDocument())], page.ContinuationToken);
                }
            }

            return new DocumentPage([], null);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.BadRequest && continuationToken is not null)
        {
            throw new InvalidContinuationTokenException(ex);
        }
    }

    public async IAsyncEnumerable<Document> ListAllAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var pages = container.GetItemQueryIterator<DocumentItem>("SELECT * FROM c WHERE c.type = 'document'");
        while (pages.HasMoreResults)
        {
            foreach (var item in await pages.ReadNextAsync(cancellationToken))
            {
                yield return item.ToDocument();
            }
        }
    }

    public async Task SaveAsync(Document document, string? etag, CancellationToken cancellationToken = default)
    {
        var item = DocumentItem.From(document);
        var key = new PartitionKey(item.Id);
        try
        {
            if (etag is null)
            {
                await container.CreateItemAsync(item, key, cancellationToken: cancellationToken);
            }
            else
            {
                await container.ReplaceItemAsync(item, item.Id, key, IfUnchanged(etag), cancellationToken);
            }
        }
        catch (CosmosException ex) when (IsConflict(ex))
        {
            throw new DocumentConflictException(item.Id, ex);
        }
    }

    public async Task DeleteAsync(string id, string etag, CancellationToken cancellationToken = default)
    {
        try
        {
            await container.DeleteItemAsync<DocumentItem>(id, new PartitionKey(id), IfUnchanged(etag), cancellationToken);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Another request already deleted it, which is the result this one wanted.
        }
        catch (CosmosException ex) when (IsConflict(ex))
        {
            throw new DocumentConflictException(id, ex);
        }
    }

    private static ItemRequestOptions IfUnchanged(string etag) => new() { IfMatchEtag = etag };

    // 409: creating an ID that exists. 412: the ETag is no longer current. 404 on replace: deleted in the meantime.
    private static bool IsConflict(CosmosException ex) =>
        ex.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound;
}
