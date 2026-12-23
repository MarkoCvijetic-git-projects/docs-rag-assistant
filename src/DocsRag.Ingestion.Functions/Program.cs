using DocsRag.Ingestion.Functions;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

// Same telemetry and resilience setup as the API.
builder.AddServiceDefaults();
builder.AddIngestion();

// Adds a span per function invocation, linked to the trace that queued the message.
builder.Services.AddOpenTelemetry().UseFunctionsWorkerDefaults();

builder.Build().Run();
