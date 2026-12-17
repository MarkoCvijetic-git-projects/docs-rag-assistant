using DocsRag.Application.Chat;

namespace DocsRag.UnitTests.Chat;

public class AnswerPromptTests
{
    [Fact]
    public void Load_ReadsTheVersionedPromptFile()
    {
        var prompt = AnswerPrompt.Load();

        Assert.Equal("answer.v1", prompt.Version);
        Assert.Contains(AnswerPrompt.RefusalText, prompt.Text, StringComparison.Ordinal);
        Assert.Contains("[n]", prompt.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_FailsForAnUnknownVersion() =>
        Assert.Throws<InvalidOperationException>(() => AnswerPrompt.Load("answer.v999"));
}
