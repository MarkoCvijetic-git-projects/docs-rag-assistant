using DocsRag.Domain.Answers;

namespace DocsRag.Application.Chat;

public sealed record AskQuestion
{
    public const int MaxQuestionLength = 2000;

    public AskQuestion(string question, IReadOnlyCollection<string> userGroups)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(question.Length, MaxQuestionLength, nameof(question));
        ArgumentNullException.ThrowIfNull(userGroups);

        Question = question;
        UserGroups = userGroups;
    }

    public string Question { get; }

    public IReadOnlyCollection<string> UserGroups { get; }
}

public enum AnswerOutcome
{
    Answered,
    Refused,
    Uncited,
    NoSources,
}

public sealed record AnswerUsage(long? InputTokens, long? OutputTokens)
{
    public static AnswerUsage None { get; } = new(0, 0);
}

public sealed record AnswerResult(
    string Answer,
    AnswerOutcome Outcome,
    IReadOnlyList<Citation> Citations,
    IReadOnlyList<string> SourceChunkIds,
    int UnknownCitationMarkers,
    AnswerUsage Usage,
    string PromptVersion)
{
    public bool Answered => Outcome == AnswerOutcome.Answered;
}
