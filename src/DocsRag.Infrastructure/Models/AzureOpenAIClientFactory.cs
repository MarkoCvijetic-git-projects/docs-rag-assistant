using System.ClientModel;
using System.ClientModel.Primitives;
using OpenAI;

namespace DocsRag.Infrastructure.Models;

internal static class AzureOpenAIClientFactory
{
    private const string TokenScope = "https://cognitiveservices.azure.com/.default";

    public static OpenAIClient Create(Uri endpoint, AuthenticationTokenProvider credential)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(credential);

#pragma warning disable OPENAI001
        return new OpenAIClient(
            new BearerTokenPolicy(credential, TokenScope),
            new OpenAIClientOptions { Endpoint = new Uri(endpoint, "openai/v1/") });
#pragma warning restore OPENAI001
    }
}
