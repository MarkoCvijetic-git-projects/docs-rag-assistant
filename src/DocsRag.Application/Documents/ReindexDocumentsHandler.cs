using DocsRag.Application.Ingestion;

namespace DocsRag.Application.Documents;

/// <summary>
/// Queues the active version of every document to be indexed again (FR-5). Documents without one are left out: they are
/// still waiting for their first processing, or it failed.
/// </summary>
public sealed class ReindexDocumentsHandler(IDocumentRepository repository, IIngestionQueue queue)
{
    /// <summary>Returns the number of queued documents. Safe to repeat after an error: a document is then indexed twice.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken = default)
    {
        var queued = 0;
        await foreach (var document in repository.ListAllAsync(cancellationToken))
        {
            if (document.ActiveVersion is { } version && !document.IsDeleting)
            {
                await queue.EnqueueAsync(new IngestDocumentMessage(document.Id, version, IngestionAction.Reindex), cancellationToken);
                queued++;
            }
        }

        return queued;
    }
}
