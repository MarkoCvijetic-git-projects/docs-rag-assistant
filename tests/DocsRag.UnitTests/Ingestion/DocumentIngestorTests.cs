using System.Text;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Parsing;
using Microsoft.Extensions.AI;

namespace DocsRag.UnitTests.Ingestion;

public class DocumentIngestorTests
{
    private const string DocumentId = "3f2b8c1e-0000-4000-8000-000000000001";

    // Small chunks (20 tokens), so a short test document gives several chunks and several embedding batches.
    private static readonly FixedSizeChunker Chunker =
        new(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions { MaxTokens = 20, OverlapTokens = 5 });

    private readonly FakeEmbeddingGenerator _embeddings = new();
    private readonly InMemoryChunkIndex _index = new();

    private DocumentIngestor CreateIngestor(int batchSize = 16) =>
        new([new MarkdownDocumentParser()], Chunker, _embeddings, _index, new IngestionOptions { EmbeddingBatchSize = batchSize });

    private static IngestDocumentCommand Command(SourceType type = SourceType.Markdown) =>
        new(DocumentId, 1, "handbook.md", type, [AccessGroups.Everyone], "company");

    private static MemoryStream Markdown(string text) => new(Encoding.UTF8.GetBytes(text));

    private static string LongMarkdown() =>
        "# Handbook\n\n## Leave\n\n" + string.Join(' ', Enumerable.Range(0, 300).Select(i => $"w{i}"));

    [Fact]
    public async Task IngestAsync_WritesEveryChunkWithItsVectorAndMetadata()
    {
        using var content = Markdown(LongMarkdown());

        var result = await CreateIngestor().IngestAsync(Command(), content, TestContext.Current.CancellationToken);

        Assert.True(result.ChunkCount > 1);
        Assert.Equal(result.ChunkCount, _index.Chunks.Count);
        Assert.All(_index.Chunks, c =>
        {
            Assert.Equal(1, c.Version);
            Assert.True(c.IsActive);
            Assert.Equal([AccessGroups.Everyone], c.AllowedGroups);
            Assert.Equal("company", c.Corpus);
            Assert.Equal(1024, c.Vector.Length);
            Assert.Equal($"{DocumentId}_1_{c.Chunk.Ordinal}", c.Id);
        });
    }

    [Fact]
    public async Task IngestAsync_EmbedsInBatchesWithTheConfiguredDimensions()
    {
        using var content = Markdown(LongMarkdown());

        var result = await CreateIngestor(batchSize: 4).IngestAsync(Command(), content, TestContext.Current.CancellationToken);

        Assert.All(_embeddings.Calls, call => Assert.InRange(call.Inputs.Count, 1, 4));
        Assert.Equal(result.ChunkCount, _embeddings.Calls.Sum(call => call.Inputs.Count));
        Assert.Equal((result.ChunkCount + 3) / 4, _embeddings.Calls.Count); // ceiling(chunks / 4)
        Assert.All(_embeddings.Calls, call => Assert.Equal(1024, call.Options?.Dimensions));
    }

    [Fact]
    public async Task IngestAsync_PairsEachChunkWithTheVectorOfItsOwnText()
    {
        using var content = Markdown(LongMarkdown());

        await CreateIngestor(batchSize: 3).IngestAsync(Command(), content, TestContext.Current.CancellationToken);

        // The fake makes each vector from its input text, so a chunk paired with the wrong vector would not match.
        Assert.All(_index.Chunks, c =>
            Assert.Equal(FakeEmbeddingGenerator.VectorFor(DocumentIngestor.EmbeddingText(c.Chunk)).ToArray(), c.Vector.ToArray()));
    }

    [Fact]
    public async Task IngestAsync_SumsTheTokensReportedByTheModel()
    {
        using var content = Markdown(LongMarkdown());

        var result = await CreateIngestor(batchSize: 4).IngestAsync(Command(), content, TestContext.Current.CancellationToken);

        // Several batches, each reporting its own usage: the result must be their sum, not the last batch only.
        Assert.True(_embeddings.Calls.Count > 1);
        Assert.Equal(result.ChunkCount * FakeEmbeddingGenerator.TokensPerInput, result.EmbeddingTokens);
    }

    [Fact]
    public async Task IngestAsync_FailedEmbedding_WritesNothing()
    {
        _embeddings.FailOnCall = 2;
        using var content = Markdown(LongMarkdown());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateIngestor(batchSize: 2).IngestAsync(Command(), content, TestContext.Current.CancellationToken));

        Assert.Empty(_index.Chunks);
    }

    [Fact]
    public async Task IngestAsync_FormatWithoutParser_Throws()
    {
        using var content = Markdown("text");

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            CreateIngestor().IngestAsync(Command(SourceType.Pdf), content, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EmbeddingText_PrefixesTitleAndHeadingPath()
    {
        var chunk = new Chunk
        {
            DocumentId = DocumentId,
            Ordinal = 0,
            Title = "Handbook",
            HeadingPath = "Leave > Annual leave",
            Content = "25 days.",
            TokenCount = 3,
            SourceType = SourceType.Markdown,
        };

        Assert.Equal("Handbook > Leave > Annual leave\n\n25 days.", DocumentIngestor.EmbeddingText(chunk));
        Assert.Equal("Handbook\n\n25 days.", DocumentIngestor.EmbeddingText(chunk with { HeadingPath = "" }));
    }

    /// <summary>Records every call; returns a vector derived from each input text, so pairing can be checked.</summary>
    private sealed class FakeEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public const int TokensPerInput = 7;

        public List<(IReadOnlyList<string> Inputs, EmbeddingGenerationOptions? Options)> Calls { get; } = [];

        public int? FailOnCall { get; set; }

        public static ReadOnlyMemory<float> VectorFor(string text)
        {
            var vector = new float[1024];
            vector[0] = text.Length;
            vector[1] = StringComparer.Ordinal.GetHashCode(text);
            return vector;
        }

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var inputs = values.ToList();
            Calls.Add((inputs, options));

            if (Calls.Count == FailOnCall)
            {
                throw new InvalidOperationException("Simulated model failure.");
            }

            var result = new GeneratedEmbeddings<Embedding<float>>(inputs.Select(text => new Embedding<float>(VectorFor(text))))
            {
                Usage = new UsageDetails { InputTokenCount = inputs.Count * TokensPerInput },
            };
            return Task.FromResult(result);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private sealed class InMemoryChunkIndex : IChunkIndex
    {
        public List<IndexedChunk> Chunks { get; } = [];

        public Task<IReadOnlyList<string>> FindKeysAsync(string documentId, int maxVersion, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SwitchAsync(IReadOnlyCollection<string> activate, IReadOnlyCollection<string> delete, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task EnsureCreatedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task UpsertAsync(IReadOnlyList<IndexedChunk> chunks, CancellationToken cancellationToken = default)
        {
            Chunks.AddRange(chunks);
            return Task.CompletedTask;
        }
    }
}
