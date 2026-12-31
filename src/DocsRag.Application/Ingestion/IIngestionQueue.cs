namespace DocsRag.Application.Ingestion;

public enum IngestionAction
{
    /// <summary>Index an uploaded version and make it the active one.</summary>
    Index,

    /// <summary>Index the active version again, after a change of chunking or parsing (FR-5).</summary>
    Reindex,

    /// <summary>Remove the document: chunks, files and metadata.</summary>
    Delete,
}

/// <summary>Asks for work on one document. Only the IDs: everything else is read fresh when it is handled.</summary>
public sealed record IngestDocumentMessage(string DocumentId, int Version, IngestionAction Action = IngestionAction.Index);

/// <summary>Port for handing documents to background processing (Service Bus, SPEC §5.2).</summary>
public interface IIngestionQueue
{
    Task EnqueueAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default);
}
