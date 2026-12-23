using Azure.Messaging.ServiceBus;
using DocsRag.Application.Ingestion;
using DocsRag.Infrastructure.Messaging;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace DocsRag.Ingestion.Functions;

/// <summary>Service Bus triggers of the ingestion pipeline (SPEC §5.2). The logic is in <see cref="ProcessDocumentHandler"/>.</summary>
public sealed partial class IngestionFunctions(ProcessDocumentHandler handler, ILogger<IngestionFunctions> logger)
{
    // The AppHost's name of the queue resource; Aspire injects the connection settings under it.
    private const string Connection = "ingestion-queue";

    /// <summary>
    /// Processes one document version. An exception returns the message to the queue, and after 5 deliveries Service Bus
    /// dead-letters it. A file that can never be processed is dead-lettered right away.
    /// </summary>
    [Function("IngestDocument")]
    public async Task IngestAsync(
        [ServiceBusTrigger(ServiceBusIngestionQueue.QueueName, Connection = Connection, AutoCompleteMessages = false)] ServiceBusReceivedMessage received,
        ServiceBusMessageActions actions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(received);
        ArgumentNullException.ThrowIfNull(actions);

        if (ServiceBusIngestionQueue.Read(received.Body) is not { } message)
        {
            await actions.DeadLetterMessageAsync(received, deadLetterReason: "InvalidMessage", cancellationToken: cancellationToken);
            return;
        }

        var result = await handler.HandleAsync(message, cancellationToken);
        LogProcessed(message.DocumentId, message.Version, result.Outcome, received.DeliveryCount);

        if (result.Outcome == ProcessOutcome.Rejected)
        {
            await actions.DeadLetterMessageAsync(
                received, deadLetterReason: "Rejected", deadLetterErrorDescription: result.Error, cancellationToken: cancellationToken);
            return;
        }

        await actions.CompleteMessageAsync(received, cancellationToken);
    }

    /// <summary>
    /// Shows a dead-lettered message in the document's status. The message is completed afterwards: the document then
    /// holds the reason, and uploading the file again is the retry.
    /// </summary>
    [Function("MarkFailedDocument")]
    public async Task MarkFailedAsync(
        [ServiceBusTrigger(ServiceBusIngestionQueue.QueueName + "/$deadletterqueue", Connection = Connection)] ServiceBusReceivedMessage received,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(received);

        LogDeadLettered(received.MessageId, received.DeadLetterReason, received.DeadLetterErrorDescription);
        if (ServiceBusIngestionQueue.Read(received.Body) is { } message)
        {
            await handler.MarkFailedAsync(message, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} version {Version}: {Outcome} (delivery {DeliveryCount})")]
    private partial void LogProcessed(string documentId, int version, ProcessOutcome outcome, int deliveryCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ingestion message {MessageId} was dead-lettered: {Reason} {Description}")]
    private partial void LogDeadLettered(string messageId, string? reason, string? description);
}
