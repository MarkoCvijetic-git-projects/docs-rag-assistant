var builder = WebApplication.CreateBuilder(args);

// Telemetry, health checks and resilient HttpClients, shared with the other services.
builder.AddServiceDefaults();

// Errors are returned as RFC 9457 ProblemDetails (SPEC §7).
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

// Turns unhandled exceptions into ProblemDetails responses instead of an HTML error page.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // OpenAPI document at /openapi/v1.json, used by the React SPA and for API docs.
    app.MapOpenApi();
}

app.MapDefaultEndpoints();

app.Run();
