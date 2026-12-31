using System.Text;
using System.Text.Json;
using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Documents;

namespace DocsRag.UnitTests.Documents;

public class DocumentHandlerTests
{
    private const string Hr = "11111111-1111-1111-1111-111111111111";

    private static readonly Caller Ana = new("ana", [Hr]);
    private static readonly Caller Colleague = new("colleague", [Hr]);
    private static readonly Caller Outsider = new("outsider", []);

    private readonly InMemoryDocumentRepository _repository = new();
    private readonly InMemoryFileStore _files = new();
    private readonly InMemoryIngestionQueue _queue = new();

    [Fact]
    public async Task Upload_StoresTheFileAndPendingMetadata()
    {
        var result = await UploadAsync("# Leave", groups: [Hr.ToUpperInvariant()]);

        Assert.Equal(UploadOutcome.Accepted, result.Outcome);
        var document = (await StoredAsync(result.Document!.Id))!;
        Assert.Equal("leave", document.Title);
        Assert.Equal("ana", document.OwnerUserId);
        Assert.Equal([Hr], document.AllowedGroups);
        Assert.Null(document.ActiveVersion);
        Assert.Equal((1, DocumentStatus.Pending), (document.Latest.Version, document.Latest.Status));
        Assert.Equal("# Leave", Encoding.UTF8.GetString(_files.Files[document.Latest.BlobPath]));
        Assert.Equal([new IngestDocumentMessage(document.Id, 1)], _queue.Messages);
    }

    [Fact]
    public async Task Upload_WithTheDocumentId_AddsAVersionAndKeepsTheFirst()
    {
        var id = (await UploadAsync("one")).Document!.Id;

        var result = await UploadAsync("two", groups: [], documentId: id);

        Assert.Equal(UploadOutcome.Accepted, result.Outcome);
        Assert.Equal([1, 2], (await StoredAsync(id))!.Versions.Select(v => v.Version));
        Assert.Equal(2, _files.Files.Count);
    }

    [Fact]
    public async Task Upload_OfTheSameContent_ChangesNothing()
    {
        var id = (await UploadAsync("one")).Document!.Id;

        var result = await UploadAsync("one", documentId: id);

        Assert.Equal(UploadOutcome.Unchanged, result.Outcome);
        Assert.Single((await StoredAsync(id))!.Versions);
    }

    [Fact]
    public async Task Upload_OfTheSameContentAfterAFailure_IsARetry()
    {
        var document = (await UploadAsync("one")).Document!;
        _repository.Put(document with { Versions = [document.Latest with { Status = DocumentStatus.Failed }] });

        var result = await UploadAsync("one", documentId: document.Id);

        Assert.Equal(UploadOutcome.Accepted, result.Outcome);
        Assert.Equal(2, result.Document!.Latest.Version);
    }

    [Fact]
    public async Task Upload_ThatCannotBeQueued_IsMarkedFailedAndThrows()
    {
        _queue.Fails = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => UploadAsync("one"));

        var page = await _repository.ListAsync([], null, 10, null, TestContext.Current.CancellationToken);
        var version = Assert.Single(page.Items).Latest;
        Assert.Equal(DocumentStatus.Failed, version.Status);
        Assert.NotNull(version.Error);
    }

    [Theory]
    [InlineData(DocumentStatus.Pending, 2)]
    [InlineData(DocumentStatus.Indexed, 1)]
    public async Task Upload_OfTheSameContent_IsQueuedAgainOnlyWhilePending(DocumentStatus status, int messages)
    {
        var document = (await UploadAsync("one")).Document!;
        _repository.Put(document with { Versions = [document.Latest with { Status = status }] });

        Assert.Equal(UploadOutcome.Unchanged, (await UploadAsync("one", documentId: document.Id)).Outcome);

        Assert.Equal(messages, _queue.Messages.Count);
    }

    [Fact]
    public async Task Upload_ThatLosesARace_IsAConflictAndKeepsTheWinnersFile()
    {
        var document = (await UploadAsync("one")).Document!;
        var winner = document.Latest with { Version = 2, BlobPath = $"{document.Id}/v2-winner/leave.md" };
        _files.Files[winner.BlobPath] = "winner"u8.ToArray();
        _repository.BeforeNextWrite = () => _repository.Put(document with { Versions = [document.Latest, winner] });

        var result = await UploadAsync("loser", documentId: document.Id);

        Assert.Equal(UploadOutcome.Conflict, result.Outcome);
        Assert.Equal(winner, (await StoredAsync(document.Id))!.Latest);
        Assert.Equal("winner"u8.ToArray(), _files.Files[winner.BlobPath]);
    }

    [Fact]
    public async Task Upload_RejectsGroupsTheCallerIsNotIn()
    {
        Assert.Equal("allowedGroups", (await UploadAsync("one", groups: ["22222222-2222-2222-2222-222222222222"])).Field);
        Assert.Equal("allowedGroups", (await UploadAsync("one", groups: [])).Field);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task Upload_CannotChangeTheGroupsOfADocument()
    {
        var id = (await UploadAsync("one", groups: [Hr])).Document!.Id;

        var result = await UploadAsync("two", groups: [AccessGroups.Everyone], documentId: id);

        Assert.Equal((UploadOutcome.Invalid, "allowedGroups"), (result.Outcome, result.Field));
    }

    [Fact]
    public async Task OnlyTheOwnerCanChangeADocument_AndOthersOutsideItsGroupsDoNotSeeIt()
    {
        var id = (await UploadAsync("one", groups: [Hr])).Document!.Id;
        var delete = new DeleteDocumentHandler(_repository, _queue);

        Assert.Equal(UploadOutcome.NotOwner, (await UploadAsync("two", documentId: id, caller: Colleague)).Outcome);
        Assert.Equal(UploadOutcome.NotFound, (await UploadAsync("two", documentId: id, caller: Outsider)).Outcome);
        Assert.Equal(DeleteOutcome.NotOwner, await delete.HandleAsync(id, Colleague, TestContext.Current.CancellationToken));
        Assert.Equal(DeleteOutcome.NotFound, await delete.HandleAsync(id, Outsider, TestContext.Current.CancellationToken));
        Assert.Single(_files.Files);
    }

    [Fact]
    public async Task Delete_MarksTheDocumentAndQueuesIt_AndCanBeRepeated()
    {
        var id = (await UploadAsync("one")).Document!.Id;
        var delete = new DeleteDocumentHandler(_repository, _queue);
        _queue.Messages.Clear();
        _queue.Fails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => delete.HandleAsync(id, Ana, TestContext.Current.CancellationToken));
        _queue.Fails = false;

        Assert.Equal(DeleteOutcome.Accepted, await delete.HandleAsync(id, Ana, TestContext.Current.CancellationToken));

        Assert.Equal(DocumentStatus.Deleting, (await StoredAsync(id))!.Latest.Status);
        Assert.Equal([new IngestDocumentMessage(id, 1, IngestionAction.Delete)], _queue.Messages);
        Assert.Equal(UploadOutcome.NotFound, (await UploadAsync("two", documentId: id)).Outcome);
    }

    [Fact]
    public async Task Reindex_QueuesTheActiveVersions()
    {
        var active = (await UploadAsync("one")).Document!;
        _repository.Put(active with { ActiveVersion = 1, Versions = [active.Latest, active.Latest with { Version = 2, Status = DocumentStatus.Failed }] });
        await UploadAsync("never indexed");
        var deleting = (await UploadAsync("deleting")).Document!;
        _repository.Put(deleting with { ActiveVersion = 1, Versions = [deleting.Latest with { Status = DocumentStatus.Deleting }] });
        _queue.Messages.Clear();

        var queued = await new ReindexDocumentsHandler(_repository, _queue).HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, queued);
        Assert.Equal([new IngestDocumentMessage(active.Id, 1, IngestionAction.Reindex)], _queue.Messages);
    }

    [Fact]
    public async Task CosmosItem_HasTheFieldsOfTheQueriesAndReadsBack()
    {
        var document = (await UploadAsync("one")).Document! with { ActiveVersion = 1 };

        var json = JsonSerializer.Serialize(DocumentItem.From(document), DocumentItem.Serializer);

        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal(document.Id, root.GetProperty("id").GetString());
        Assert.Equal("document", root.GetProperty("type").GetString());
        Assert.Equal("Pending", root.GetProperty("status").GetString());
        Assert.Equal("everyone", root.GetProperty("allowedGroups")[0].GetString());
        Assert.True(root.TryGetProperty("createdAt", out _));

        var read = JsonSerializer.Deserialize<DocumentItem>(json, DocumentItem.Serializer)!.ToDocument();
        Assert.Equivalent(document, read, strict: true);
    }

    private async Task<Document?> StoredAsync(string id) =>
        (await _repository.GetAsync(id, TestContext.Current.CancellationToken))?.Document;

    private async Task<UploadResult> UploadAsync(string text, string[]? groups = null, string? documentId = null, Caller? caller = null)
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return await new UploadDocumentHandler(_repository, _files, _queue, TimeProvider.System).HandleAsync(
            new UploadDocument("leave.md", "text/markdown", content, groups ?? (documentId is null ? [AccessGroups.Everyone] : []), documentId),
            caller ?? Ana,
            TestContext.Current.CancellationToken);
    }
}
