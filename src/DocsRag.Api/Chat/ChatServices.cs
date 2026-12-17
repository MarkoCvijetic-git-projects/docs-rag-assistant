using Azure.Core;
using Azure.Identity;
using DocsRag.Application.Chat;
using DocsRag.Application.Retrieval;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Search;
using Microsoft.Extensions.AI;

namespace DocsRag.Api.Chat;

public static class ChatServices
{
    public static IHostApplicationBuilder AddChat(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var configuration = builder.Configuration;
        var answerOptions = configuration.GetSection("Chat").Get<AnswerOptions>() ?? new AnswerOptions();
        var retrievalOptions = configuration.GetSection("Retrieval").Get<RetrievalOptions>() ?? new RetrievalOptions();

        builder.Services.AddSingleton(answerOptions);
        builder.Services.AddSingleton(retrievalOptions);
        builder.Services.AddSingleton(AnswerPrompt.Load(answerOptions.PromptVersion));
        builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());

        builder.Services.AddSingleton(sp => AzureOpenAIChat.Create(
            RequiredEndpoint(configuration, "openai"),
            configuration["Models:ChatDeployment"] ?? "chat",
            sp.GetRequiredService<TokenCredential>()));

        builder.Services.AddSingleton(sp => AzureOpenAIEmbeddings.Create(
            RequiredEndpoint(configuration, "openai"),
            configuration["Models:EmbeddingDeployment"] ?? "embedding",
            sp.GetRequiredService<TokenCredential>(),
            ChunkIndexSchema.VectorDimensions));

        builder.Services.AddSingleton<IRetriever>(sp => AzureSearchRetriever.Create(
            RequiredEndpoint(configuration, "search"),
            sp.GetRequiredService<TokenCredential>(),
            sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>(),
            sp.GetRequiredService<RetrievalOptions>(),
            configuration["Search:IndexName"] ?? ChunkIndexSchema.DefaultIndexName));

        builder.Services.AddScoped<AskQuestionHandler>();

        return builder;
    }

    private static Uri RequiredEndpoint(IConfiguration configuration, string name) =>
        Uri.TryCreate(configuration.GetConnectionString(name), UriKind.Absolute, out var endpoint)
            ? endpoint
            : throw new InvalidOperationException(
                $"ConnectionStrings:{name} must be the endpoint URL of the Azure resource (see src/DocsRag.AppHost/AppHost.cs).");
}
