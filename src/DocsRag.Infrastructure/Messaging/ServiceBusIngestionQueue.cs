using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Messaging.ServiceBus;
using DocsRag.Application.Ingestion;

namespace DocsRag.Infrastructure.Messaging;

/// <summary><see cref="IIngestionQueue"/> on the Service Bus queue <c>ingestion</c>.</summary>
public sealed class ServiceBusIngestionQueue(ServiceBusSender sender) : IIngestionQueue
{
    public const string QueueName = "ingestion";

    private static readonly JsonSerializerOptions Serializer = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task EnqueueAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default) =>
        await sender.SendMessageAsync(Write(message), cancellationToken);

    public static ServiceBusMessage Write(IngestDocumentMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new ServiceBusMessage(BinaryData.FromObjectAsJson(message, Serializer))
        {
            ContentType = "application/json",
            MessageId = $"{message.DocumentId}_{message.Version}_{message.Action}",
        };
    }

    /// <summary>The message in a queue message's body, or null when the body isn't one.</summary>
    public static IngestDocumentMessage? Read(BinaryData body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            var message = body.ToObjectFromJson<IngestDocumentMessage>(Serializer);
            return string.IsNullOrEmpty(message?.DocumentId) || message.Version < 1 ? null : message;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
