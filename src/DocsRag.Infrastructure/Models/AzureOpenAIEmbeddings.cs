using System.ClientModel;
using Microsoft.Extensions.AI;

namespace DocsRag.Infrastructure.Models;

public static class AzureOpenAIEmbeddings
{
    public static IEmbeddingGenerator<string, Embedding<float>> Create(
        Uri endpoint,
        string deployment,
        AuthenticationTokenProvider credential,
        int dimensions)
    {
        ArgumentException.ThrowIfNullOrEmpty(deployment);

        return AzureOpenAIClientFactory.Create(endpoint, credential)
            .GetEmbeddingClient(deployment)
            .AsIEmbeddingGenerator(dimensions);
    }
}
