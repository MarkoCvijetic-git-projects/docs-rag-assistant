using Azure.Messaging.ServiceBus;
using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.Infrastructure.Documents;
using DocsRag.Infrastructure.Messaging;
using Microsoft.Azure.Cosmos;

namespace DocsRag.Api.Documents;

public static class DocumentServices
{
    public static IHostApplicationBuilder AddDocuments(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The names are the AppHost's resource names. A storage outage must not take the chat down, so no health checks here.
        builder.AddAzureBlobContainerClient("documents-blob", settings => settings.DisableHealthChecks = true);
        builder.AddAzureCosmosDatabase(
            "docsrag", configureClientOptions: (_, options) => options.UseSystemTextJsonSerializerWithOptions = DocumentItem.Serializer);

        builder.AddAzureServiceBusClient("ingestion-queue");

        builder.Services.AddSingleton<IIngestionQueue>(sp =>
            new ServiceBusIngestionQueue(sp.GetRequiredService<ServiceBusClient>().CreateSender(ServiceBusIngestionQueue.QueueName)));
        builder.Services.AddSingleton<IDocumentFileStore, BlobDocumentFileStore>();
        builder.Services.AddSingleton<IDocumentRepository>(sp =>
            new CosmosDocumentRepository(sp.GetRequiredService<Database>().GetContainer("documents")));

        // Stands in for the signed-in user until #27, which replaces it with the user of the request's token.
        builder.Services.AddSingleton(new Caller(
            "local-developer", builder.Configuration.GetSection("LocalCaller:Groups").Get<string[]>() ?? []));

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<UploadDocumentHandler>();
        builder.Services.AddScoped<DeleteDocumentHandler>();
        builder.Services.AddScoped<ReindexDocumentsHandler>();

        return builder;
    }
}
