var builder = DistributedApplication.CreateBuilder(args);

// The API, added by path (relative to this AppHost folder). Its endpoints come from its launchSettings.json.
// The /health check lets the dashboard show when the API is actually ready, not just started.
// Ingestion Functions, Azurite, the Service Bus emulator and the Azure resources are wired in #5.
builder.AddDotnetProject("api", "../DocsRag.Api/DocsRag.Api.csproj")
    .WithHttpHealthCheck("/health");

builder.Build().Run();
