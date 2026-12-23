using Microsoft.Extensions.AI;

namespace DocsRag.Evals;

/// <summary>
/// Records the model ID and tokens of every chat call that reaches the model, for the run's configuration and cost.
/// It sits inside the response cache, so a cached response is neither called nor counted.
/// </summary>
public sealed class UsageRecordingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public long InputTokens { get; private set; }

    public long OutputTokens { get; private set; }

    public string? ModelId { get; private set; }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        InputTokens += response.Usage?.InputTokenCount ?? 0;
        OutputTokens += response.Usage?.OutputTokenCount ?? 0;
        ModelId ??= response.ModelId;
        return response;
    }
}
