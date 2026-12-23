namespace DocsRag.Application.Documents;

public enum DeleteOutcome
{
    Deleted,
    NotFound,
    NotOwner,
    Conflict,
}

/// <summary>
/// Deletes a document's files and then its metadata. The metadata goes last: if a step fails, the document is still
/// there and the delete can be repeated. Chunks in the search index are removed with #21, by the ingestion identity;
/// the API may only read the index (SPEC §6).
/// </summary>
public sealed class DeleteDocumentHandler(IDocumentRepository repository, IDocumentFileStore files)
{
    public async Task<DeleteOutcome> HandleAsync(string id, Caller caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var stored = await repository.GetAsync(id, cancellationToken);
        if (stored is null || !stored.Document.IsVisibleTo(caller.Groups))
        {
            return DeleteOutcome.NotFound;
        }

        if (stored.Document.OwnerUserId != caller.UserId)
        {
            return DeleteOutcome.NotOwner;
        }

        await files.DeleteAllAsync(id, cancellationToken);

        try
        {
            await repository.DeleteAsync(id, stored.ETag, cancellationToken);
        }
        catch (DocumentConflictException)
        {
            return DeleteOutcome.Conflict;
        }

        return DeleteOutcome.Deleted;
    }
}
