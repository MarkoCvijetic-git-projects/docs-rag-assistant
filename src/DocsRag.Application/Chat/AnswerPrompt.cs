namespace DocsRag.Application.Chat;

public sealed record AnswerPrompt(string Version, string Text)
{
    public const string RefusalText = "I don't have that information in the documentation.";

    public const string DefaultVersion = "answer.v1";

    public static AnswerPrompt Load(string version = DefaultVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        var resourceName = $"DocsRag.Prompts.{version}.md";
        using var stream = typeof(AnswerPrompt).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Prompt '{version}' was not found ({resourceName}).");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd().ReplaceLineEndings("\n").Trim();

        if (!text.Contains(RefusalText, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Prompt '{version}' does not contain the refusal sentence \"{RefusalText}\".");
        }

        return new AnswerPrompt(version, text);
    }
}
