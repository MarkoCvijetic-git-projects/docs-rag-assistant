using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.UnitTests.Documents;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DocsRag.IntegrationTests;

public class DocumentEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient CreateClient(string environment = "Development") => factory
        .WithWebHostBuilder(builder => builder
            .UseEnvironment(environment)
            .ConfigureTestServices(services =>
            {
                services.AddSingleton<IDocumentRepository>(new InMemoryDocumentRepository());
                services.AddSingleton<IDocumentFileStore>(new InMemoryFileStore());
                services.AddSingleton<IIngestionQueue>(new InMemoryIngestionQueue());
            }))
        .CreateClient();

    [Fact]
    public async Task Document_CanBeUploadedReadListedVersionedAndDeleted()
    {
        using var client = CreateClient();

        var (status, uploaded) = await UploadAsync(client, "# One", "everyone");
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal((1, "Pending"), (uploaded.GetProperty("version").GetInt32(), uploaded.GetProperty("status").GetString()));
        var id = uploaded.GetProperty("id").GetString()!;

        (status, var second) = await UploadAsync(client, "# Two", null, id);
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(2, second.GetProperty("version").GetInt32());

        (status, _) = await UploadAsync(client, "# Two", null, id);
        Assert.Equal(HttpStatusCode.OK, status);

        (status, var document) = await SendAsync(client, HttpMethod.Get, $"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("leave.md", document.GetProperty("fileName").GetString());
        Assert.Equal(2, document.GetProperty("version").GetInt32());

        (_, var list) = await SendAsync(client, HttpMethod.Get, "/api/documents?status=pending");
        Assert.Equal(1, list.GetProperty("items").GetArrayLength());
        (_, list) = await SendAsync(client, HttpMethod.Get, "/api/documents?status=Failed");
        Assert.Equal(0, list.GetProperty("items").GetArrayLength());

        (status, _) = await SendAsync(client, HttpMethod.Delete, $"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.Accepted, status);
        (_, document) = await SendAsync(client, HttpMethod.Get, $"/api/documents/{id}");
        Assert.Equal("Deleting", document.GetProperty("status").GetString());

        (status, var reindex) = await SendAsync(client, HttpMethod.Post, "/api/admin/reindex");
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(0, reindex.GetProperty("queued").GetInt32());
    }

    [Fact]
    public async Task List_IsPaged()
    {
        using var client = CreateClient();
        await UploadAsync(client, "one", "everyone");
        await UploadAsync(client, "two", "everyone");

        var (_, first) = await SendAsync(client, HttpMethod.Get, "/api/documents?limit=1");
        var token = first.GetProperty("continuationToken").GetString();
        var (_, last) = await SendAsync(client, HttpMethod.Get, $"/api/documents?limit=1&continuationToken={token}");

        Assert.Equal(1, last.GetProperty("items").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, last.GetProperty("continuationToken").ValueKind);
    }

    [Theory]
    [InlineData("?status=Unknown", "status")]
    [InlineData("?status=1", "status")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?limit=101", "limit")]
    [InlineData("?continuationToken=wrong", "continuationToken")]
    public async Task List_RejectsInvalidParameters(string query, string field)
    {
        using var client = CreateClient();

        var (status, problem) = await SendAsync(client, HttpMethod.Get, "/api/documents" + query);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Upload_RejectsInvalidInputWithProblemDetails()
    {
        using var client = CreateClient();

        var (status, problem) = await UploadAsync(client, "text", null);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(problem.GetProperty("errors").TryGetProperty("allowedGroups", out _));

        (status, problem) = await UploadAsync(client, "text", "everyone", fileName: "tool.exe");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));

        (status, problem) = await UploadAsync(client, null, "everyone");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));

        (status, _) = await UploadAsync(client, "text", null, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task Endpoints_DoNotExistOutsideDevelopment()
    {
        using var client = CreateClient("Production");

        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(client, "text", "everyone")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, "/api/documents")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, "/api/admin/reindex")).Status);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(
        HttpClient client, string? text, string? group, string? documentId = null, string fileName = "leave.md")
    {
        using var form = new MultipartFormDataContent();
        if (text is not null)
        {
            var file = new StringContent(text);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "file", fileName);
        }

        if (group is not null)
        {
            form.Add(new StringContent(group), "allowedGroups");
        }

        form.Add(new StringContent(documentId ?? string.Empty), "documentId");
        return await SendAsync(client, HttpMethod.Post, "/api/documents", form);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        HttpClient client, HttpMethod method, string path, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (response.StatusCode, body.Length == 0 ? default : JsonDocument.Parse(body).RootElement);
    }
}
