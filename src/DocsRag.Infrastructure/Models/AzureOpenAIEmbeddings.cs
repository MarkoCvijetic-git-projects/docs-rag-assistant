using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;

namespace DocsRag.Infrastructure.Models;

/// <summary>
/// Creates the embedding generator for Azure OpenAI, exposed as <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/>
/// so the rest of the code never sees the OpenAI SDK.
/// </summary>
public static class AzureOpenAIEmbeddings
{
    // Entra ID tokens for Azure OpenAI are issued for this audience, whatever the resource's name.
    private const string TokenScope = "https://cognitiveservices.azure.com/.default";

    /// <param name="endpoint">Resource endpoint, e.g. <c>https://my-resource.openai.azure.com/</c> (Bicep output <c>openaiEndpoint</c>).</param>
    /// <param name="deployment">Deployment name, <c>embedding</c> in infra/main.bicep. Never the model name, so the model can change behind it.</param>
    /// <param name="credential">Entra ID credential, e.g. DefaultAzureCredential. No API keys (NFR-3).</param>
    /// <param name="dimensions">Vector length requested from the model (ADR-0005: 1024).</param>
    public static IEmbeddingGenerator<string, Embedding<float>> Create(
        Uri endpoint,
        string deployment,
        AuthenticationTokenProvider credential,
        int dimensions)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrEmpty(deployment);

        // Azure OpenAI's "v1" API is OpenAI-compatible, so the plain OpenAI SDK talks to it; only the base address
        // and the authentication differ. The SDK retries 429 and 5xx responses and honours retry-after (NFR-7).
        // The constructor that takes a token policy (Entra ID instead of an API key) is still marked experimental
        // (OPENAI001). It is the documented way to use Entra ID with the v1 endpoint; the alternative, an API key,
        // is ruled out by NFR-3. The suppression covers this one call, and a package update that changes it
        // fails the build here, in one place.
#pragma warning disable OPENAI001
        var client = new OpenAIClient(
            new BearerTokenPolicy(credential, TokenScope),
            new OpenAIClientOptions { Endpoint = new Uri(endpoint, "openai/v1/") });
#pragma warning restore OPENAI001

        // On Azure the "model" of a request is the deployment name.
        return client.GetEmbeddingClient(deployment).AsIEmbeddingGenerator(dimensions);
    }
}
