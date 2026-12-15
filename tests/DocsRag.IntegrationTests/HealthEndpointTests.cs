using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocsRag.IntegrationTests;

/// <summary>
/// Starts the whole API in memory (TestServer, no real port) and calls it over HTTP.
/// IClassFixture shares one factory, so the app starts once for all tests in this class.
/// </summary>
public class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task HealthEndpoints_ReturnOk(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
