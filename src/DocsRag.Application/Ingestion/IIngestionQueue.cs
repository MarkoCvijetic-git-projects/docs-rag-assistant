namespace DocsRag.Application.Ingestion;

/// <summary>Asks for one document version to be processed. Only the IDs: everything else is read fresh when it is handled.</summary>
public sealed record IngestDocumentMessage(string DocumentId, int Version);

/// <summary>Port for handing uploaded documents to background processing (Service Bus, SPEC §5.2).</summary>
public interface IIngestionQueue
{
    Task EnqueueAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default);
}
