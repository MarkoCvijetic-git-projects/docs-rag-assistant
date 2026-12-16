using Azure.Search.Documents.Indexes.Models;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Search;

namespace DocsRag.UnitTests.Ingestion;

/// <summary>
/// Checks the index built in code against SPEC §8.1, without calling Azure: the schema is a plain object until it is sent.
/// </summary>
public class ChunkIndexSchemaTests
{
    private static readonly SearchIndex Index = ChunkIndexSchema.Build();

    private static SearchField Field(string name) => Assert.Single(Index.Fields, f => f.Name == name);

    [Fact]
    public void Build_HasEveryFieldFromTheSpecInCamelCase()
    {
        Assert.Equal("chunks-v1", Index.Name);
        Assert.Equal(
            ["id", "documentId", "version", "isActive", "allowedGroups", "title", "headingPath", "content",
             "contentVector", "sourceType", "page", "ordinal", "sourceUrl", "corpus", "tokenCount"],
            Index.Fields.Select(f => f.Name));
    }

    [Fact]
    public void Build_KeyIsId()
    {
        Assert.Equal("id", Assert.Single(Index.Fields, f => f.IsKey == true).Name);
    }

    [Theory]
    [InlineData("documentId")]
    [InlineData("version")]
    [InlineData("isActive")]
    [InlineData("allowedGroups")]
    [InlineData("sourceType")]
    [InlineData("corpus")]
    public void Build_SecurityAndVersionFieldsAreFilterable(string name)
    {
        // isActive and allowedGroups are in every query filter (SPEC §10.1); without IsFilterable the filter fails.
        Assert.True(Field(name).IsFilterable);
    }

    [Fact]
    public void Build_AllowedGroupsIsACollectionOfStrings()
    {
        Assert.Equal(SearchFieldDataType.Collection(SearchFieldDataType.String), Field("allowedGroups").Type);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("headingPath")]
    [InlineData("content")]
    public void Build_TextFieldsAreSearchable(string name)
    {
        Assert.True(Field(name).IsSearchable);
    }

    [Fact]
    public void Build_ContentVectorMatchesTheEmbeddingModel()
    {
        var vector = Field("contentVector");

        Assert.Equal(SearchFieldDataType.Collection(SearchFieldDataType.Single), vector.Type);
        Assert.Equal(new IngestionOptions().EmbeddingDimensions, vector.VectorSearchDimensions);
        Assert.Equal(ChunkIndexSchema.VectorProfile, vector.VectorSearchProfileName);

        var profile = Assert.Single(Index.VectorSearch.Profiles);
        var algorithm = Assert.IsType<HnswAlgorithmConfiguration>(Assert.Single(Index.VectorSearch.Algorithms));
        Assert.Equal(algorithm.Name, profile.AlgorithmConfigurationName);
        Assert.Equal(VectorSearchAlgorithmMetric.Cosine, algorithm.Parameters.Metric);
    }

    [Fact]
    public void From_MapsAnIndexedChunkToTheIndexShape()
    {
        var chunk = new Chunk
        {
            DocumentId = "doc-1",
            Ordinal = 3,
            Title = "Handbook",
            HeadingPath = "Leave",
            Content = "25 days.",
            TokenCount = 3,
            SourceType = SourceType.Markdown,
            SourceUrl = "https://example.com",
        };
        var indexed = new IndexedChunk(chunk, 2, true, [AccessGroups.Everyone], "msdocs", new float[] { 0.1f, 0.2f });

        var document = ChunkSearchDocument.From(indexed);

        Assert.Equal("doc-1_2_3", document.Id);
        Assert.Equal("markdown", document.SourceType);
        Assert.Equal(2, document.Version);
        Assert.Equal(3, document.Ordinal);
        Assert.Equal("msdocs", document.Corpus);
        Assert.Equal([AccessGroups.Everyone], document.AllowedGroups);
        Assert.Equal([0.1f, 0.2f], document.ContentVector);
    }
}
