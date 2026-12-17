using Microsoft.Extensions.AI;

namespace DocsRag.Application.Chat;

public sealed class AnswerOptions
{
    public string PromptVersion { get; init; } = AnswerPrompt.DefaultVersion;

    public int TopK { get; init; } = 5;

    public int SourceTokenBudget { get; init; } = 6000;

    public ReasoningEffort ReasoningEffort { get; init; } = ReasoningEffort.Low;

    public int MaxOutputTokens { get; init; } = 4096;
}
