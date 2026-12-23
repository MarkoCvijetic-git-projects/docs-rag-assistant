using DocsRag.Api.Chat;
using DocsRag.Api.Documents;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddChat();
builder.AddDocuments();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Anyone could upload and delete: these endpoints have no authentication until #27, so no other environment gets them.
    app.MapDocumentEndpoints();
}

app.MapDefaultEndpoints();
app.MapChatEndpoints();

app.Run();
