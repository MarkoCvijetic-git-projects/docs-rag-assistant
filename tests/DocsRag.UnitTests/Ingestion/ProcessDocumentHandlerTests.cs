using Azure.Search.Documents.Models;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Messaging;
using DocsRag.Infrastructure.Parsing;
using DocsRag.Infrastructure.Search;
using DocsRag.UnitTests.Documents;
using Microsoft.Extensions.AI;

namespace DocsRag.UnitTests.Ingestion;

public class ProcessDocumentHandlerTests
{
    private const string Id = "3f2b8c1e-0000-4000-8000-000000000001";

    // More than one chunk of 512 tokens.
    private static readonly string Long = "# Leave\n\n" + string.Join(" ", Enumerable.Repeat("Every employee has 25 days.", 200));

    private readonly InMemoryDocumentRepository _repository = new();
    private readonly InMemoryFileStore _files = new();
    private readonly KeyedChunkIndex _index = new();
    private readonly StubEmbeddings _embeddings = new();

    private ProcessDocumentHandler Handler => new(
        _repository, _files, _index, new DocumentIngestor(
            [new MarkdownDocumentParser()],
            new FixedSizeChunker(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions()),
            _embeddings, _index, new IngestionOptions()));

    [Fact]
    public async Task Process_IndexesTheVersionAndActivatesIt()
    {
        Put(Version(1));

        var result = await ProcessAsync(1);

        Assert.Equal(ProcessOutcome.Indexed, result.Outcome);
        var document = await DocumentAsync();
        Assert.Equal(1, document.ActiveVersion);
        Assert.Equal((DocumentStatus.Indexed, 1, 7L), (document.Latest.Status, document.Latest.ChunkCount, document.Latest.EmbeddingTokens));
        var chunk = Assert.Single(_index.Chunks.Values);
        Assert.True(chunk.IsActive);
        Assert.Equal(document.AllowedGroups, chunk.AllowedGroups);
    }

    [Fact]
    public async Task Process_IsProcessingWhileItRuns()
    {
        Put(Version(1));
        DocumentStatus? during = null;
        _embeddings.OnCall = async () => during = (await DocumentAsync()).Latest.Status;

        await ProcessAsync(1);

        Assert.Equal(DocumentStatus.Processing, during);
    }

    [Fact]
    public async Task Process_TheSameMessageTwice_DoesTheWorkOnce()
    {
        Put(Version(1));
        await ProcessAsync(1);

        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(1)).Outcome);

        Assert.Equal(1, _embeddings.Calls);
    }

    [Fact]
    public async Task Process_AfterACrash_OverwritesTheSameChunks()
    {
        Put(Version(1));
        await ProcessAsync(1);
        var keys = _index.Chunks.Keys.ToList();
        Put(Version(1) with { Status = DocumentStatus.Processing }); // the worker stopped before it saved the result

        Assert.Equal(ProcessOutcome.Indexed, (await ProcessAsync(1)).Outcome);

        Assert.Equal(keys, _index.Chunks.Keys);
    }

    [Fact]
    public async Task Process_ANewVersion_ReplacesTheOldOne()
    {
        Put(Version(1, Long), Version(2));
        await ProcessAsync(1);
        Assert.True(_index.Chunks.Count > 1);
        bool[]? during = null;
        _index.BeforeSwitch = () => during = [.. _index.Chunks.Values.Select(c => c.IsActive == (c.Version == 1))];

        await ProcessAsync(2);

        Assert.All(during!, onlyTheOldVersionWasActive => Assert.True(onlyTheOldVersionWasActive));
        var chunk = Assert.Single(_index.Chunks.Values);
        Assert.Equal((2, true), (chunk.Version, chunk.IsActive));
        Assert.Equal(2, (await DocumentAsync()).ActiveVersion);
    }

    [Fact]
    public async Task Process_ANewVersionThatFails_LeavesTheOldOneInUse()
    {
        Put(Version(1), Version(2, "   "));
        await ProcessAsync(1);

        await ProcessAsync(2);

        Assert.Equal(1, (await DocumentAsync()).ActiveVersion);
        Assert.Equal([(1, true)], _index.Chunks.Values.Select(c => (c.Version, c.IsActive)));
    }

    [Fact]
    public async Task Process_AnOlderVersionThatFinishesLast_IsRemoved()
    {
        Put(Version(1), Version(2));
        _embeddings.OnCall = async () =>
        {
            _embeddings.OnCall = null;
            await ProcessAsync(2);
        };

        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(1)).Outcome);
        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(1)).Outcome); // delivered again

        Assert.Equal(2, (await DocumentAsync()).ActiveVersion);
        Assert.Equal([(2, true)], _index.Chunks.Values.Select(c => (c.Version, c.IsActive)));
    }

    [Fact]
    public async Task Process_AfterACrashBeforeTheSwitch_FinishesIt()
    {
        Put(Version(1), Version(2));
        await ProcessAsync(1);
        _index.BeforeSwitch = () => throw new HttpRequestException();
        await Assert.ThrowsAsync<HttpRequestException>(() => ProcessAsync(2));
        Assert.Equal([1], _index.Chunks.Values.Where(c => c.IsActive).Select(c => c.Version));
        _index.BeforeSwitch = null;

        await ProcessAsync(2);

        Assert.Equal(DocumentStatus.Indexed, (await DocumentAsync()).Latest.Status);
        Assert.Equal([(2, true)], _index.Chunks.Values.Select(c => (c.Version, c.IsActive)));
    }

    [Fact]
    public async Task Reindex_StaysActiveAndRemovesChunksThatNoLongerExist()
    {
        Put(Version(1, Long));
        await ProcessAsync(1);
        var before = _index.Chunks.Count;
        _files.Files[Version(1).BlobPath] = "# Leave\n\nShort."u8.ToArray(); // stands for a chunker that makes fewer chunks
        bool? active = null;
        _index.BeforeSwitch = () => active = _index.Chunks.Values.All(c => c.IsActive);

        Assert.Equal(ProcessOutcome.Indexed, (await ProcessAsync(1, IngestionAction.Reindex)).Outcome);

        Assert.True(before > 1);
        Assert.True(active);
        Assert.Single(_index.Chunks);
        Assert.Equal((DocumentStatus.Indexed, 1), ((await DocumentAsync()).Latest.Status, (await DocumentAsync()).Latest.ChunkCount));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // chunks that are too new for the search to find
    public async Task Delete_RemovesChunksFilesAndMetadata(bool searchable)
    {
        Put(Version(1), Version(2, Long));
        await ProcessAsync(1);
        await ProcessAsync(2);
        _files.Files["other/v1/leave.md"] = [];
        await MarkDeletingAsync();
        _index.IsSearchable = searchable;

        Assert.Equal(ProcessOutcome.Deleted, (await ProcessAsync(2, IngestionAction.Delete)).Outcome);
        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(2, IngestionAction.Delete)).Outcome); // delivered again

        Assert.Empty(_index.Chunks);
        Assert.Equal(["other/v1/leave.md"], _files.Files.Keys);
        Assert.Null(await _repository.GetAsync(Id, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Process_ADocumentThatIsDeletedMeanwhile_LeavesNoChunks(bool finished)
    {
        Put(Version(1));
        _index.IsSearchable = false;
        _embeddings.OnCall = async () =>
        {
            await MarkDeletingAsync();
            if (finished)
            {
                await ProcessAsync(1, IngestionAction.Delete);
            }
        };

        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(1)).Outcome);

        Assert.Empty(_index.Chunks);
        Assert.Equal(finished, await _repository.GetAsync(Id, TestContext.Current.CancellationToken) is null);
    }

    [Fact]
    public async Task Delete_ThatFails_KeepsTheDocumentAndSaysSo()
    {
        Put(Version(1));
        await ProcessAsync(1);
        await MarkDeletingAsync();
        _index.BeforeSwitch = () => throw new HttpRequestException();

        await Assert.ThrowsAsync<HttpRequestException>(() => ProcessAsync(1, IngestionAction.Delete));
        await Handler.MarkFailedAsync(new IngestDocumentMessage(Id, 1, IngestionAction.Delete), TestContext.Current.CancellationToken);

        var version = (await DocumentAsync()).Latest;
        Assert.Equal(DocumentStatus.Deleting, version.Status);
        Assert.NotNull(version.Error);
        Assert.Single(_files.Files);
    }

    [Fact]
    public void SwitchActions_DeleteBeforeTheyActivate()
    {
        var actions = AzureSearchChunkIndex.SwitchActions(["new"], ["old"]).ToList();

        Assert.Equal([IndexActionType.Delete, IndexActionType.Merge], actions.Select(a => a.ActionType));
        Assert.Equal(["old", "new"], actions.Select(a => a.Document["id"]));
        Assert.Equal(true, actions[1].Document["isActive"]);
    }

    [Fact]
    public async Task Process_KeepsAVersionThatWasUploadedMeanwhile()
    {
        Put(Version(1));
        _embeddings.OnCall = async () =>
        {
            var document = await DocumentAsync();
            _repository.Put(document with { Versions = [.. document.Versions, Version(2)] });
        };

        await ProcessAsync(1);

        Assert.Equal(
            [DocumentStatus.Indexed, DocumentStatus.Pending], (await DocumentAsync()).Versions.Select(v => v.Status));
    }

    [Fact]
    public async Task Process_ATemporaryError_ThrowsAndFailsOnlyAfterDeadLettering()
    {
        Put(Version(1));
        _embeddings.OnCall = () => throw new HttpRequestException("https://internal.example");

        await Assert.ThrowsAsync<HttpRequestException>(() => ProcessAsync(1));
        var version = (await DocumentAsync()).Latest;
        Assert.Equal(DocumentStatus.Processing, version.Status);

        await Handler.MarkFailedAsync(new IngestDocumentMessage(Id, 1), TestContext.Current.CancellationToken);

        version = (await DocumentAsync()).Latest;
        Assert.Equal(DocumentStatus.Failed, version.Status);
        Assert.Equal("Processing failed (HttpRequestException).", version.Error);
    }

    [Theory]
    [InlineData(SourceType.Pdf, "text")]
    [InlineData(SourceType.Markdown, "   ")]
    public async Task Process_AFileThatCanNeverWork_IsRejectedWithoutARetry(SourceType type, string text)
    {
        Put(Version(1, text) with { SourceType = type });

        var result = await ProcessAsync(1);

        Assert.Equal(ProcessOutcome.Rejected, result.Outcome);
        Assert.Equal(result.Error, (await DocumentAsync()).Latest.Error);
        Assert.Empty(_index.Chunks);
    }

    [Fact]
    public async Task DeletedDocumentsAndIndexedVersions_AreLeftAlone()
    {
        Assert.Equal(ProcessOutcome.Skipped, (await ProcessAsync(1)).Outcome);

        Put(Version(1));
        await ProcessAsync(1);
        await Handler.MarkFailedAsync(new IngestDocumentMessage(Id, 1), TestContext.Current.CancellationToken);

        Assert.Equal(DocumentStatus.Indexed, (await DocumentAsync()).Latest.Status);
    }

    [Fact]
    public void QueueMessage_ReadsBackAndRejectsOtherContent()
    {
        var message = new IngestDocumentMessage(Id, 2, IngestionAction.Delete);

        Assert.Equal(message, ServiceBusIngestionQueue.Read(ServiceBusIngestionQueue.Write(message).Body));
        // A message that was queued before the action existed.
        Assert.Equal(new IngestDocumentMessage(Id, 2), ServiceBusIngestionQueue.Read(BinaryData.FromString($$"""{"documentId":"{{Id}}","version":2}""")));
        Assert.Null(ServiceBusIngestionQueue.Read(BinaryData.FromString("not json")));
        Assert.Null(ServiceBusIngestionQueue.Read(BinaryData.FromString("{}")));
    }

    private void Put(params DocumentVersion[] versions) =>
        _repository.Put(new Document(Id, "leave", "ana", [AccessGroups.Everyone], versions, DateTimeOffset.UnixEpoch));

    private DocumentVersion Version(int number, string text = "# Leave\n\n25 days.")
    {
        var path = $"{Id}/v{number}/leave.md";
        _files.Files[path] = System.Text.Encoding.UTF8.GetBytes(text);
        return new DocumentVersion(
            number, "leave.md", path, "text/markdown", SourceType.Markdown, text.Length, $"hash{number}", DocumentStatus.Pending, DateTimeOffset.UnixEpoch);
    }

    private Task<ProcessResult> ProcessAsync(int version, IngestionAction action = IngestionAction.Index) =>
        Handler.HandleAsync(new IngestDocumentMessage(Id, version, action), TestContext.Current.CancellationToken);

    private async Task MarkDeletingAsync()
    {
        var document = await DocumentAsync();
        _repository.Put(document with { Versions = [.. document.Versions.SkipLast(1), document.Latest with { Status = DocumentStatus.Deleting }] });
    }

    private async Task<Document> DocumentAsync() =>
        (await _repository.GetAsync(Id, TestContext.Current.CancellationToken))!.Document;

    /// <summary>Keeps one chunk per key, like the real index.</summary>
    private sealed class KeyedChunkIndex : IChunkIndex
    {
        public SortedDictionary<string, IndexedChunk> Chunks { get; } = new(StringComparer.Ordinal);

        public bool IsSearchable { get; set; } = true;

        public Action? BeforeSwitch { get; set; }

        public Task<IReadOnlyList<string>> FindKeysAsync(string documentId, int maxVersion, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(
                [.. Chunks.Where(c => IsSearchable && c.Value.Chunk.DocumentId == documentId && c.Value.Version <= maxVersion).Select(c => c.Key)]);

        public Task SwitchAsync(
            IReadOnlyCollection<string> activate, IReadOnlyCollection<string> delete, CancellationToken cancellationToken = default)
        {
            BeforeSwitch?.Invoke();
            foreach (var key in delete)
            {
                Chunks.Remove(key);
            }

            foreach (var key in activate)
            {
                Chunks[key] = Chunks[key] with { IsActive = true }; // throws when it is gone, like a merge
            }

            return Task.CompletedTask;
        }

        public Task EnsureCreatedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task UpsertAsync(IReadOnlyList<IndexedChunk> chunks, CancellationToken cancellationToken = default)
        {
            foreach (var chunk in chunks)
            {
                Chunks[chunk.Id] = chunk;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class StubEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
    {
        public int Calls { get; private set; }

        public Func<Task>? OnCall { get; set; }

        public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (OnCall is not null)
            {
                await OnCall();
            }

            return new GeneratedEmbeddings<Embedding<float>>(values.Select(_ => new Embedding<float>(new float[1024])))
            {
                Usage = new UsageDetails { InputTokenCount = 7 },
            };
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
