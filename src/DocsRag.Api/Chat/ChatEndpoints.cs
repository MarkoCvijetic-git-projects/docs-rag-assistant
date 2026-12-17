using DocsRag.Application.Chat;
using DocsRag.Domain.Answers;
using Microsoft.AspNetCore.Http.HttpResults;

namespace DocsRag.Api.Chat;

public sealed record ChatRequest(string? Question);

public sealed record ChatResponse(
    string Answer,
    bool Answered,
    IReadOnlyList<CitationResponse> Citations,
    UsageResponse Usage);

public sealed record CitationResponse(
    int N,
    string DocumentId,
    string Title,
    string Section,
    int? Page,
    string? Url,
    string Snippet)
{
    public static CitationResponse From(Citation citation) => new(
        citation.N,
        citation.DocumentId,
        citation.Title,
        citation.Section,
        citation.Page,
        citation.Url,
        citation.Snippet);
}

public sealed record UsageResponse(long? InputTokens, long? OutputTokens);

public static partial class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/api/chat", AskAsync)
            .WithName("Chat")
            .WithSummary("Answers a question from the documentation, with numbered citations.");

        return app;
    }

    private static async Task<Results<Ok<ChatResponse>, ValidationProblem>> AskAsync(
        ChatRequest request,
        AskQuestionHandler handler,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var question = request.Question?.Trim();
        if (string.IsNullOrEmpty(question))
        {
            return Invalid("The question is required.");
        }

        if (question.Length > AskQuestion.MaxQuestionLength)
        {
            return Invalid($"The question may have at most {AskQuestion.MaxQuestionLength} characters.");
        }

        var result = await handler.HandleAsync(new AskQuestion(question, []), cancellationToken);

        var logger = loggerFactory.CreateLogger(typeof(ChatEndpoints));
        LogAnswer(logger, result.Outcome, result.Citations.Count, result.SourceChunkIds.Count, result.PromptVersion);
        if (result.UnknownCitationMarkers > 0)
        {
            LogUnknownMarkers(logger, result.UnknownCitationMarkers, result.SourceChunkIds.Count);
        }

        return TypedResults.Ok(new ChatResponse(
            result.Answer,
            result.Answered,
            [.. result.Citations.Select(CitationResponse.From)],
            new UsageResponse(result.Usage.InputTokens, result.Usage.OutputTokens)));
    }

    private static ValidationProblem Invalid(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["question"] = [message] });

    [LoggerMessage(Level = LogLevel.Information, Message = "Answer {Outcome} with {CitationCount} citations from {SourceCount} sources (prompt {PromptVersion})")]
    private static partial void LogAnswer(ILogger logger, AnswerOutcome outcome, int citationCount, int sourceCount, string promptVersion);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removed {MarkerCount} citation markers that point to no source ({SourceCount} sources)")]
    private static partial void LogUnknownMarkers(ILogger logger, int markerCount, int sourceCount);
}
