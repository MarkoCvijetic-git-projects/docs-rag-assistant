using DocsRag.Domain.Documents;

namespace DocsRag.UnitTests.Ingestion;

public class ChunkKeyTests
{
    [Fact]
    public void Create_JoinsDocumentVersionAndOrdinal()
    {
        Assert.Equal("3f2b8c1e-aaaa_2_7", ChunkKey.Create("3f2b8c1e-aaaa", 2, 7));
    }

    [Theory]
    [InlineData("caf/ready/index")] // a path: '/' is not allowed in a search key
    [InlineData("doc_1")]           // '_' is the separator
    [InlineData("dokument-č")]      // non-ASCII letter
    public void Create_DocumentIdWithInvalidCharacters_Throws(string documentId)
    {
        Assert.Throws<ArgumentException>(() => ChunkKey.Create(documentId, 1, 0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, -1)]
    public void Create_InvalidVersionOrOrdinal_Throws(int version, int ordinal)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChunkKey.Create("doc-1", version, ordinal));
    }

    [Fact]
    public void FromName_IsStableAndAValidKeyPart()
    {
        var first = DocumentId.FromName("caf/ready/landing-zone/index.md");
        var second = DocumentId.FromName("caf/ready/landing-zone/index.md");

        Assert.Equal(first, second);
        Assert.NotEqual(first, DocumentId.FromName("caf/ready/landing-zone/design-areas.md"));
        Assert.True(Guid.TryParse(first, out _));
        ChunkKey.Create(first, 1, 0); // does not throw
    }

    [Fact]
    public void FromName_GivesTheSameIdOnEveryMachine()
    {
        // A fixed expected value: if hashing or formatting ever changes, every corpus chunk would get a new key
        // and a re-index would leave the old chunks behind as duplicates. This test makes that change visible.
        Assert.Equal("61372421-414e-7779-e393-03d01f4be419", DocumentId.FromName("caf/ready/landing-zone/index.md"));
    }
}
