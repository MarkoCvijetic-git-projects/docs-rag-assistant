using DocsRag.Application.Retrieval;
using Microsoft.Extensions.AI;

namespace DocsRag.Application.Chat;

public sealed class AskQuestionHandler
{
    private readonly IRetriever _retriever;
    private readonly IChatClient _chatClient;
    private readonly AnswerPrompt _prompt;
    private readonly AnswerOptions _options;

    public AskQuestionHandler(IRetriever retriever, IChatClient chatClient, AnswerPrompt prompt, AnswerOptions options)
    {
        _retriever = retriever ?? throw new ArgumentNullException(nameof(retriever));
        _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<AnswerResult> HandleAsync(AskQuestion query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var retrieved = await _retriever.RetrieveAsync(
            new RetrievalQuery(query.Question, query.UserGroups, _options.TopK), cancellationToken);
        var sources = SourcePrompt.WithinBudget(retrieved, _options.SourceTokenBudget);

        if (sources.Count == 0)
        {
            return Refusal(AnswerOutcome.NoSources, sources, 0, AnswerUsage.None);
        }

        ChatMessage[] messages =
        [
            new(ChatRole.System, _prompt.Text),
            new(ChatRole.User, SourcePrompt.Build(query.Question, sources)),
        ];
        var chatOptions = new ChatOptions
        {
            Reasoning = new ReasoningOptions { Effort = _options.ReasoningEffort },
            MaxOutputTokens = _options.MaxOutputTokens,
        };

        var response = await _chatClient.GetResponseAsync(messages, chatOptions, cancellationToken);
        var usage = new AnswerUsage(response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);
        var cited = CitationMapper.Map(response.Text, sources);

        if (cited.Citations.Count == 0)
        {
            var outcome = CitationMapper.IsRefusal(cited.Text) ? AnswerOutcome.Refused : AnswerOutcome.Uncited;
            return Refusal(outcome, sources, cited.UnknownMarkers, usage);
        }

        return new AnswerResult(
            cited.Text,
            AnswerOutcome.Answered,
            cited.Citations,
            [.. sources.Select(s => s.Id)],
            cited.UnknownMarkers,
            usage,
            _prompt.Version);
    }

    private AnswerResult Refusal(
        AnswerOutcome outcome,
        IReadOnlyList<RetrievedChunk> sources,
        int unknownMarkers,
        AnswerUsage usage) => new(
            AnswerPrompt.RefusalText,
            outcome,
            [],
            [.. sources.Select(s => s.Id)],
            unknownMarkers,
            usage,
            _prompt.Version);
}
