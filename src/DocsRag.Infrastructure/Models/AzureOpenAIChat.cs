using System.ClientModel;
using Microsoft.Extensions.AI;

namespace DocsRag.Infrastructure.Models;

public static class AzureOpenAIChat
{
    public static IChatClient Create(Uri endpoint, string deployment, AuthenticationTokenProvider credential)
    {
        ArgumentException.ThrowIfNullOrEmpty(deployment);

        return AzureOpenAIClientFactory.Create(endpoint, credential)
            .GetChatClient(deployment)
            .AsIChatClient();
    }
}
