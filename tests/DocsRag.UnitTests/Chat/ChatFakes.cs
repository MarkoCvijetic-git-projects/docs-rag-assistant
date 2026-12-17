using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using Microsoft.Extensions.AI;

namespace DocsRag.UnitTests.Chat;

internal sealed class FakeRetriever(params RetrievedChunk[] results) : IRetriever
{
    public List<RetrievalQuery> Queries { get; } = [];

    public string Name => "fake";

    public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        Queries.Add(query);
        return Task.FromResult<IReadOnlyList<RetrievedChunk>>(results);
    }
}

internal sealed class FakeChatClient(string answer) : IChatClient
{
    public List<(IReadOnlyList<ChatMessage> Messages, ChatOptions? Options)> Calls { get; } = [];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(([.. messages], options));
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer))
        {
            Usage = new UsageDetails { InputTokenCount = 1200, OutputTokenCount = 80 },
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

internal static class Sources
{
    public static RetrievedChunk Chunk(
        int ordinal,
        string content = "Landing zones are the foundation.",
        int tokenCount = 100,
        string title = "Landing zones",
        string headingPath = "Ready > Landing zone",
        string? url = "https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/") => new(
            $"doc-a_1_{ordinal}",
            new Chunk
            {
                DocumentId = "doc-a",
                Ordinal = ordinal,
                Title = title,
                HeadingPath = headingPath,
                Content = content,
                TokenCount = tokenCount,
                SourceType = SourceType.Markdown,
                SourceUrl = url,
            },
            1,
            0.9);
}
