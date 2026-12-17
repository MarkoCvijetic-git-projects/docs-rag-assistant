namespace DocsRag.SmokeTests;

public sealed record SmokeSettings(Uri OpenAIEndpoint, Uri SearchEndpoint, string ChatDeployment, string EmbeddingDeployment)
{
    public const string SkipReason =
        "Smoke tests run against dev Azure resources. Set DOCSRAG_OPENAI_ENDPOINT and DOCSRAG_SEARCH_ENDPOINT to run them.";

    public static SmokeSettings? FromEnvironment()
    {
        if (!Uri.TryCreate(Environment.GetEnvironmentVariable("DOCSRAG_OPENAI_ENDPOINT"), UriKind.Absolute, out var openai)
            || !Uri.TryCreate(Environment.GetEnvironmentVariable("DOCSRAG_SEARCH_ENDPOINT"), UriKind.Absolute, out var search))
        {
            return null;
        }

        return new SmokeSettings(
            openai,
            search,
            Environment.GetEnvironmentVariable("DOCSRAG_CHAT_DEPLOYMENT") ?? "chat",
            Environment.GetEnvironmentVariable("DOCSRAG_EMBEDDING_DEPLOYMENT") ?? "embedding");
    }
}
