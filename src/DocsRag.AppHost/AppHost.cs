// Local development topology (SPEC §5.1). Run with: dotnet run --project src/DocsRag.AppHost
//
//   api ──► blob container "documents" ◄── ingestion
//    │                               ▲
//    └──► Service Bus queue "ingestion" ─┘
//   api, ingestion ──► Cosmos DB "docsrag" (documents, conversations)
//   api, ingestion ──► Azure OpenAI, Azure AI Search (real Azure resources, no emulators)
//
// Emulators run as containers, so Docker or Podman must be running.

var builder = DistributedApplication.CreateBuilder(args);

// ---------- Local emulators (containers) ----------

// Azurite: emulates Blob, Queue and Table storage.
// Blob container "documents" holds uploaded originals: documents/{docId}/v{n}-{hash}/{fileName} (SPEC §5.2).
// The same account is also the Functions host storage (leases, keys), see WithHostStorage below.
var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite
        // Keep blobs between runs; without a volume every restart starts with an empty emulator.
        .WithDataVolume());
// Resource names must be unique across the whole AppHost, so the resource is "documents-blob"
// while the real container keeps the SPEC name "documents".
var documents = storage.AddBlobContainer("documents-blob", blobContainerName: "documents");

// Service Bus emulator (needs its own SQL Server container, which Aspire adds automatically).
// The "ingestion" queue carries IngestDocument messages from the API to the Functions app.
var serviceBus = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator();
var ingestionQueue = serviceBus.AddServiceBusQueue("ingestion-queue", queueName: "ingestion")
    .WithProperties(queue =>
    {
        // After 5 failed deliveries the message moves to the dead-letter queue (SPEC §5.2, NFR-7).
        queue.MaxDeliveryCount = 5;
    });

// Cosmos DB emulator with the database and containers from ADR-0004.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsEmulator(emulator => emulator.WithDataVolume());
var database = cosmos.AddCosmosDatabase("docsrag");
// One document (with its versions) per logical partition.
database.AddContainer("cosmos-documents", "/id", containerName: "documents");
// All of one user's conversations in one partition.
database.AddContainer("cosmos-conversations", "/userId", containerName: "conversations");

// ---------- Real Azure resources (no local emulator exists) ----------

// Only the endpoint is configured, never a key: the services authenticate with DefaultAzureCredential
// (locally: your `az login` / Visual Studio account; in Azure: Managed Identity).
// Set once per machine, outside the repo:
//   dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:openai "https://<name>.openai.azure.com/"
//   dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:search "https://<name>.search.windows.net"
// The resources and their role assignments are created in #7.
var openai = builder.AddConnectionString("openai");
var search = builder.AddConnectionString("search");

// ---------- Services ----------

// WithReference injects connection information as configuration (e.g. ConnectionStrings__cosmos).
// WaitFor delays the start until the dependency is healthy, so the first request doesn't fail
// while an emulator is still booting.
var api = builder.AddDotnetProject("api", "../DocsRag.Api/DocsRag.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(documents).WaitFor(documents)
    .WithReference(ingestionQueue).WaitFor(ingestionQueue)
    .WithReference(database).WaitFor(database)
    .WithReference(openai)
    .WithReference(search);

builder.AddAzureFunctionsProject("ingestion", "../DocsRag.Ingestion.Functions/DocsRag.Ingestion.Functions.csproj")
    // The Functions host needs a storage account for its own state; reuse Azurite instead of a second one.
    .WithHostStorage(storage)
    .WithReference(documents).WaitFor(documents)
    .WithReference(ingestionQueue).WaitFor(ingestionQueue)
    .WithReference(database).WaitFor(database)
    .WithReference(openai)
    .WithReference(search)
    // Start after the API so the dashboard shows the services in request-flow order.
    .WaitFor(api);

builder.Build().Run();
