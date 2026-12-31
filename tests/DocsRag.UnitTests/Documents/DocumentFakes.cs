using DocsRag.Application.Documents;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;

namespace DocsRag.UnitTests.Documents;

/// <summary>In-memory metadata with ETags that behave like those of Cosmos DB: every write changes them.</summary>
internal sealed class InMemoryDocumentRepository : IDocumentRepository
{
    private readonly Dictionary<string, StoredDocument> _items = [];
    private int _etag;

    /// <summary>Runs before the next write, to simulate another request that gets there first.</summary>
    public Action? BeforeNextWrite { get; set; }

    public void Put(Document document) => _items[document.Id] = new StoredDocument(document, $"{++_etag}");

    public Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.GetValueOrDefault(id));

    public Task<DocumentPage> ListAsync(
        IReadOnlyList<string> userGroups, DocumentStatus? status, int limit, string? continuationToken, CancellationToken cancellationToken = default)
    {
        if (continuationToken is not null && !int.TryParse(continuationToken, out _))
        {
            throw new InvalidContinuationTokenException();
        }

        var skip = continuationToken is null ? 0 : int.Parse(continuationToken, System.Globalization.CultureInfo.InvariantCulture);
        var visible = _items.Values.Select(s => s.Document)
            .Where(d => d.IsVisibleTo(userGroups) && (status is null || d.Latest.Status == status))
            .OrderByDescending(d => d.CreatedAt).ThenBy(d => d.Id, StringComparer.Ordinal).ToList();
        var next = skip + limit < visible.Count ? $"{skip + limit}" : null;
        return Task.FromResult(new DocumentPage(visible.Skip(skip).Take(limit).ToList(), next));
    }

    public async IAsyncEnumerable<Document> ListAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        foreach (var stored in _items.Values.ToList())
        {
            yield return stored.Document;
        }
    }

    public Task SaveAsync(Document document, string? etag, CancellationToken cancellationToken = default)
    {
        Check(document.Id, etag);
        Put(document);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string id, string etag, CancellationToken cancellationToken = default)
    {
        Check(id, etag);
        _items.Remove(id);
        return Task.CompletedTask;
    }

    private void Check(string id, string? etag)
    {
        var before = BeforeNextWrite;
        BeforeNextWrite = null;
        before?.Invoke();

        if (_items.GetValueOrDefault(id)?.ETag != etag)
        {
            throw new DocumentConflictException(id);
        }
    }
}

internal sealed class InMemoryIngestionQueue : IIngestionQueue
{
    public List<IngestDocumentMessage> Messages { get; } = [];

    public bool Fails { get; set; }

    public Task EnqueueAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default)
    {
        if (Fails)
        {
            throw new InvalidOperationException("Simulated queue failure.");
        }

        Messages.Add(message);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryFileStore : IDocumentFileStore
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Files[path] = copy.ToArray();
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(new MemoryStream(Files[path]));

    public Task DeleteAllAsync(string documentId, CancellationToken cancellationToken = default)
    {
        foreach (var path in Files.Keys.Where(p => p.StartsWith(documentId + "/", StringComparison.Ordinal)).ToList())
        {
            Files.Remove(path);
        }

        return Task.CompletedTask;
    }
}
