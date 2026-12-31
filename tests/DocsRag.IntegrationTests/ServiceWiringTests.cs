extern alias functions;

using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using functions::DocsRag.Ingestion.Functions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DocsRag.IntegrationTests;

/// <summary>
/// Creates the real adapters from connection strings in the form Aspire injects for the emulators. Creating a client
/// opens no connection, so this checks names, formats and registrations, not that the services answer.
/// </summary>
public class ServiceWiringTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Key = "c2VjcmV0"; // "secret" in Base64; the emulators don't need a real one

    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["ConnectionStrings:documents-blob"] =
            $"DefaultEndpointsProtocol=http;AccountName=dev;AccountKey={Key};BlobEndpoint=http://127.0.0.1:1/dev;ContainerName=documents",
        ["ConnectionStrings:docsrag"] = $"AccountEndpoint=https://127.0.0.1:1/;AccountKey={Key};Database=docsrag",
        ["ConnectionStrings:ingestion-queue"] =
            $"Endpoint=sb://127.0.0.1;SharedAccessKeyName=dev;SharedAccessKey={Key};UseDevelopmentEmulator=true;EntityPath=ingestion",
        ["ConnectionStrings:openai"] = "https://example.openai.azure.com/",
        ["ConnectionStrings:search"] = "https://example.search.windows.net",
    };

    [Fact]
    public void Api_CreatesTheDocumentHandlers()
    {
        using var api = factory.WithWebHostBuilder(builder =>
        {
            foreach (var (name, value) in Settings)
            {
                builder.UseSetting(name, value);
            }
        });
        using var scope = api.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UploadDocumentHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<DeleteDocumentHandler>());
    }

    [Fact]
    public void IngestionFunctions_CreateTheirHandler()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(Settings);
        builder.AddIngestion();
        using var host = builder.Build();

        Assert.NotNull(host.Services.GetRequiredService<ProcessDocumentHandler>());
        // Every format that can be uploaded has a parser.
        Assert.Equal(Enum.GetValues<SourceType>(), host.Services.GetServices<IDocumentParser>().Select(p => p.SourceType).Order());
    }
}
