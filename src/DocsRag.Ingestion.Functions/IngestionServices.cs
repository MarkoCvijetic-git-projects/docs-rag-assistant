using Azure.Core;
using Azure.Identity;
using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Documents;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Parsing;
using DocsRag.Infrastructure.Search;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DocsRag.Ingestion.Functions;

public static class IngestionServices
{
    public static IHostApplicationBuilder AddIngestion(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var configuration = builder.Configuration;
        var options = new IngestionOptions();

        // The names are the AppHost's resource names.
        builder.AddAzureBlobContainerClient("documents-blob");
        builder.AddAzureCosmosDatabase(
            "docsrag", configureClientOptions: (_, client) => client.UseSystemTextJsonSerializerWithOptions = DocumentItem.Serializer);

        builder.Services.AddSingleton<IDocumentFileStore, BlobDocumentFileStore>();
        builder.Services.AddSingleton<IDocumentRepository>(sp =>
            new CosmosDocumentRepository(sp.GetRequiredService<Database>().GetContainer("documents")));

        builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
        builder.Services.AddSingleton(sp => AzureOpenAIEmbeddings.Create(
            RequiredEndpoint(configuration, "openai"),
            configuration["Models:EmbeddingDeployment"] ?? "embedding",
            sp.GetRequiredService<TokenCredential>(),
            options.EmbeddingDimensions));

        // The index must exist (scripts/ingest-local.cs creates it): this app's identity may write chunks, not change the schema.
        builder.Services.AddSingleton<IChunkIndex>(sp => AzureSearchChunkIndex.Create(
            RequiredEndpoint(configuration, "search"),
            sp.GetRequiredService<TokenCredential>(),
            configuration["Search:IndexName"] ?? ChunkIndexSchema.DefaultIndexName));

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton<IDocumentParser, MarkdownDocumentParser>();
        builder.Services.AddSingleton<IDocumentParser, PdfDocumentParser>();
        builder.Services.AddSingleton<IDocumentParser, DocxDocumentParser>();
        builder.Services.AddSingleton<IChunker>(_ => new FixedSizeChunker(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions()));
        builder.Services.AddSingleton<DocumentIngestor>();
        builder.Services.AddSingleton<ProcessDocumentHandler>();

        return builder;
    }

    private static Uri RequiredEndpoint(IConfiguration configuration, string name) =>
        Uri.TryCreate(configuration.GetConnectionString(name), UriKind.Absolute, out var endpoint)
            ? endpoint
            : throw new InvalidOperationException(
                $"ConnectionStrings:{name} must be the endpoint URL of the Azure resource (see src/DocsRag.AppHost/AppHost.cs).");
}
