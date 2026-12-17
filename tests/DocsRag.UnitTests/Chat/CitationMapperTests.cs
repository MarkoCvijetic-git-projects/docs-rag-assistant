using DocsRag.Application.Chat;

namespace DocsRag.UnitTests.Chat;

public class CitationMapperTests
{
    private static readonly IReadOnlyList<DocsRag.Application.Retrieval.RetrievedChunk> TwoSources =
        [Sources.Chunk(0, content: "First."), Sources.Chunk(1, content: "Second.", headingPath: "Ready > Subscriptions")];

    [Fact]
    public void Map_TurnsMarkersIntoCitationsOrderedByNumber()
    {
        var cited = CitationMapper.Map("Use subscriptions [2]. Start with a landing zone [1].", TwoSources);

        Assert.Equal("Use subscriptions [2]. Start with a landing zone [1].", cited.Text);
        Assert.Equal([1, 2], cited.Citations.Select(c => c.N));
        Assert.Equal("Ready > Subscriptions", cited.Citations[1].Section);
        Assert.Equal("Second.", cited.Citations[1].Snippet);
        Assert.Equal(0, cited.UnknownMarkers);
    }

    [Fact]
    public void Map_CitesASourceOnceWhenItIsReferencedManyTimes()
    {
        var cited = CitationMapper.Map("A [1]. B [1]. C [1][1].", TwoSources);

        Assert.Single(cited.Citations);
    }

    [Fact]
    public void Map_SplitsCommaSeparatedMarkers()
    {
        var cited = CitationMapper.Map("Both apply [1, 2].", TwoSources);

        Assert.Equal("Both apply [1][2].", cited.Text);
        Assert.Equal(2, cited.Citations.Count);
    }

    [Theory]
    [InlineData("Fact [3].", "Fact.", 1)]
    [InlineData("Fact [0].", "Fact.", 1)]
    [InlineData("Fact [1, 7].", "Fact [1].", 1)]
    [InlineData("Fact [99999999999999].", "Fact.", 1)]
    public void Map_RemovesMarkersThatPointToNoSource(string answer, string expected, int unknown)
    {
        var cited = CitationMapper.Map(answer, TwoSources);

        Assert.Equal(expected, cited.Text);
        Assert.Equal(unknown, cited.UnknownMarkers);
    }

    [Fact]
    public void Map_LeavesTextWithoutMarkersUnchanged()
    {
        var cited = CitationMapper.Map("No citations here.", TwoSources);

        Assert.Equal("No citations here.", cited.Text);
        Assert.Empty(cited.Citations);
    }

    [Theory]
    [InlineData("I don't have that information in the documentation.", true)]
    [InlineData("i don't have that information in the documentation", true)]
    [InlineData("Sorry. I don't have that information in the documentation.", true)]
    [InlineData("Landing zones are the foundation.", false)]
    public void IsRefusal_RecognisesTheRefusalSentence(string answer, bool expected) =>
        Assert.Equal(expected, CitationMapper.IsRefusal(answer));

    [Fact]
    public void Snippet_CutsLongContentAtAWordBoundary()
    {
        var content = string.Join(' ', Enumerable.Repeat("landing", 60));

        var snippet = CitationMapper.Snippet(content);

        Assert.True(snippet.Length <= CitationMapper.SnippetLength + 1);
        Assert.EndsWith("landing…", snippet, StringComparison.Ordinal);
    }

    [Fact]
    public void Snippet_CollapsesWhitespace() =>
        Assert.Equal("a b c", CitationMapper.Snippet("a\n\n b\t c "));
}
