using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;

namespace DocsRag.Application.Documents;

public enum DeleteOutcome
{
    /// <summary>The document is marked as <see cref="DocumentStatus.Deleting"/> and the worker will remove it.</summary>
    Accepted,
    NotFound,
    NotOwner,
    Conflict,
}

/// <summary>
/// Starts deleting a document. The worker does the rest (<see cref="ProcessDocumentHandler"/>), because the API may only
/// read the search index (SPEC §6). The mark is saved before the message is sent: if sending fails, the document is still
/// there as <c>Deleting</c>, and deleting it again sends the message again.
/// </summary>
public sealed class DeleteDocumentHandler(IDocumentRepository repository, IIngestionQueue queue)
{
    public async Task<DeleteOutcome> HandleAsync(string id, Caller caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var stored = await repository.GetAsync(id, cancellationToken);
        if (stored is null || !stored.Document.IsVisibleTo(caller.Groups))
        {
            return DeleteOutcome.NotFound;
        }

        var document = stored.Document;
        if (document.OwnerUserId != caller.UserId)
        {
            return DeleteOutcome.NotOwner;
        }

        var deleting = document.Latest with { Status = DocumentStatus.Deleting, Error = null };
        try
        {
            await repository.SaveAsync(
                document with { Versions = [.. document.Versions.SkipLast(1), deleting] }, stored.ETag, cancellationToken);
        }
        catch (DocumentConflictException)
        {
            return DeleteOutcome.Conflict;
        }

        await queue.EnqueueAsync(new IngestDocumentMessage(id, deleting.Version, IngestionAction.Delete), cancellationToken);
        return DeleteOutcome.Accepted;
    }
}
