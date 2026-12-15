using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Chunking;

namespace DocsRag.UnitTests.Ingestion;

public class FixedSizeChunkerTests
{
    private static readonly FixedSizeChunker SmallChunker =
        new(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions { MaxTokens = 20, OverlapTokens = 5 });

    // "w0 w1 w2 ..." gives text where every word is unique, so a chunk's position in the text can be found with IndexOf.
    private static string Words(int from, int count) =>
        string.Join(' ', Enumerable.Range(from, count).Select(i => $"w{i}"));

    private static ParsedDocument Document(params DocumentSection[] sections) =>
        new("Handbook", SourceType.Markdown, sections, "https://example.com/handbook");

    [Fact]
    public void Split_ShortDocument_GivesOneChunkWithDocumentMetadata()
    {
        var chunker = new FixedSizeChunker(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions());
        var document = Document(new DocumentSection(["Leave"], "Employees get 25 days of annual leave."));

        var chunk = Assert.Single(chunker.Split("doc-1", document));

        Assert.Equal("doc-1", chunk.DocumentId);
        Assert.Equal(0, chunk.Ordinal);
        Assert.Equal("Handbook", chunk.Title);
        Assert.Equal("Leave", chunk.HeadingPath);
        Assert.Equal("Employees get 25 days of annual leave.", chunk.Content);
        Assert.Equal("https://example.com/handbook", chunk.SourceUrl);
        Assert.Equal(SourceType.Markdown, chunk.SourceType);
        Assert.Equal(EmbeddingTokenizer.Instance.CountTokens(chunk.Content), chunk.TokenCount);
    }

    [Fact]
    public void Split_LongDocument_GivesFullWindowsWithOverlapThatCoverTheWholeText()
    {
        var text = Words(0, 200);
        var chunks = SmallChunker.Split("doc-1", Document(new DocumentSection([], text)));

        Assert.True(chunks.Count > 1);
        Assert.Equal(Enumerable.Range(0, chunks.Count), chunks.Select(c => c.Ordinal));

        // Every chunk but the last is a full window; the last one may be shorter.
        Assert.All(chunks.SkipLast(1), c => Assert.Equal(20, c.TokenCount));
        Assert.InRange(chunks[^1].TokenCount, 1, 20);

        // Coverage: the first chunk starts at the beginning of the text and the last one ends at its end.
        Assert.StartsWith(chunks[0].Content, text, StringComparison.Ordinal);
        Assert.EndsWith(chunks[^1].Content, text, StringComparison.Ordinal);

        // Overlap: each chunk starts before the previous one ends, so no text falls between two chunks.
        for (var i = 1; i < chunks.Count; i++)
        {
            var previousEnd = text.IndexOf(chunks[i - 1].Content, StringComparison.Ordinal) + chunks[i - 1].Content.Length;
            var start = text.IndexOf(chunks[i].Content, StringComparison.Ordinal);
            Assert.True(start < previousEnd, $"Chunk {i} starts at {start}, after chunk {i - 1} ends at {previousEnd}.");
        }
    }

    [Fact]
    public void Split_ExactlyOneWindowOfTokens_DoesNotAddAChunkThatOnlyRepeatsTheOverlap()
    {
        // Find a text of exactly 20 tokens, then check that it gives one chunk, not a second chunk with the last 5 tokens.
        var text = Enumerable.Range(1, 100).Select(n => Words(0, n)).First(t => EmbeddingTokenizer.Instance.CountTokens(t) == 20);

        var chunk = Assert.Single(SmallChunker.Split("doc-1", Document(new DocumentSection([], text))));

        Assert.Equal(text, chunk.Content);
    }

    [Fact]
    public void Split_ChunkSpanningSections_TakesHeadingPathOfSectionItStartsIn()
    {
        var document = Document(
            new DocumentSection(["Leave"], Words(0, 8)),
            new DocumentSection(["Pay"], Words(100, 60)));

        var chunks = SmallChunker.Split("doc-1", document);

        // The first window covers all of "Leave" and the start of "Pay", but keeps only the "Leave" path.
        Assert.Contains("w100", chunks[0].Content, StringComparison.Ordinal);
        Assert.Equal("Leave", chunks[0].HeadingPath);
        Assert.Equal("Pay", chunks[^1].HeadingPath);
    }

    [Fact]
    public void Split_EmptyDocument_GivesNoChunks()
    {
        Assert.Empty(SmallChunker.Split("doc-1", Document()));
    }

    [Fact]
    public void Split_CyrillicText_KeepsTheOriginalCharacters()
    {
        var text = string.Concat(Enumerable.Repeat("Запослени имају право на годишњи одмор од 25 радних дана. ", 10)).Trim();

        var chunks = SmallChunker.Split("doc-1", Document(new DocumentSection(["Одмор"], text)));

        Assert.True(chunks.Count > 1); // Cyrillic needs more tokens per word than English
        Assert.All(chunks, c => Assert.Contains(c.Content, text, StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.Equal("Одмор", c.HeadingPath));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, -1)]
    [InlineData(10, 10)]
    [InlineData(10, 11)]
    public void Constructor_InvalidOptions_Throws(int maxTokens, int overlapTokens)
    {
        var options = new FixedSizeChunkerOptions { MaxTokens = maxTokens, OverlapTokens = overlapTokens };

        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => new FixedSizeChunker(EmbeddingTokenizer.Instance, options));
    }

    [Fact]
    public void Name_IsFixed()
    {
        Assert.Equal("fixed", SmallChunker.Name);
    }
}
