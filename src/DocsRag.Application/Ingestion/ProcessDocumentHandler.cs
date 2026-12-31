using DocsRag.Application.Documents;
using DocsRag.Domain.Documents;

namespace DocsRag.Application.Ingestion;

public enum ProcessOutcome
{
    /// <summary>The version is in the search index, and answers use it.</summary>
    Indexed,

    /// <summary>The document and everything that belonged to it are gone.</summary>
    Deleted,

    /// <summary>Nothing to do: the document was deleted, this version is already indexed, or a newer one is active.</summary>
    Skipped,

    /// <summary>The file can't be processed, and trying again would not change that.</summary>
    Rejected,
}

public sealed record ProcessResult(ProcessOutcome Outcome, string? Error = null);

/// <summary>
/// Handles one queued message: indexes a document version (<c>Pending</c> → <c>Processing</c> → <c>Indexed</c>, SPEC §8.2),
/// indexes the active version again, or deletes the document.
/// <para>
/// A message can arrive more than once, and a worker can stop at any point, so every step is safe to repeat. The metadata
/// decides which version is active, because its ETag lets only one of two workers win. The index follows it (SPEC §9.4).
/// </para>
/// <para>
/// A failed attempt only records the error. The version becomes <c>Failed</c> in <see cref="MarkFailedAsync"/>, when the
/// message has reached the dead-letter queue. That also covers a worker that crashed and never got to report anything.
/// </para>
/// </summary>
public sealed class ProcessDocumentHandler(
    IDocumentRepository repository, IDocumentFileStore files, IChunkIndex index, DocumentIngestor ingestor)
{
    private const string Corpus = "company";
    private const int MaxSaveAttempts = 5;

    public Task<ProcessResult> HandleAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        return message.Action == IngestionAction.Delete
            ? DeleteAsync(message, cancellationToken)
            : IndexAsync(message, cancellationToken);
    }

    /// <summary>Shows a dead-lettered message in the document (FR-6), with the last recorded error.</summary>
    public Task MarkFailedAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A document that couldn't be deleted stays Deleting: it may already have lost its chunks or files.
        return message.Action == IngestionAction.Delete
            ? UpdateAsync(
                message, (d, v) => With(d, v with { Error = "The document couldn't be deleted. Delete it again." }), cancellationToken, isDeleting: true)
            : UpdateAsync(
                message,
                (d, v) => v.Status == DocumentStatus.Indexed
                    ? null
                    : With(d, v with { Status = DocumentStatus.Failed, Error = v.Error ?? "Processing stopped before it finished." }),
                cancellationToken);
    }

    private async Task<ProcessResult> IndexAsync(IngestDocumentMessage message, CancellationToken cancellationToken)
    {
        var isReindex = message.Action == IngestionAction.Reindex;
        var document = await UpdateAsync(
            message,
            (d, v) => (v.Status == DocumentStatus.Indexed && !isReindex) || d.ActiveVersion > v.Version
                ? null
                : With(d, v with { Status = DocumentStatus.Processing, Error = null }),
            cancellationToken);
        if (document is null)
        {
            return await SkipAsync(message, chunkCount: 0, cancellationToken);
        }

        var version = document.Versions.Single(v => v.Version == message.Version);
        try
        {
            var before = await KeysAsync(document, version.Version, cancellationToken);

            // Answers must never mix two versions (FR-3), so a new version is written as inactive and switched on at the end.
            // When the active version is indexed again it stays active, or the document would be missing from answers for as
            // long as this takes. Its chunks are replaced one by one, but all of them come from the same file.
            var isActive = isReindex && document.ActiveVersion == version.Version;

            IngestionResult result;
            await using (var content = await files.OpenReadAsync(version.BlobPath, cancellationToken))
            {
                result = await ingestor.IngestAsync(
                    new IngestDocumentCommand(
                        document.Id, version.Version, version.FileName, version.SourceType, document.AllowedGroups, Corpus, isActive),
                    content,
                    cancellationToken);
            }

            if (result.ChunkCount == 0)
            {
                return await RejectAsync("The document contains no text. Scanned pages can't be read.");
            }

            // First the metadata. Of two versions processed at the same time, the newer one wins whichever finishes first.
            var claimed = await UpdateAsync(
                message,
                (d, v) => d.ActiveVersion > v.Version
                    ? null
                    : With(d, v with { ChunkCount = result.ChunkCount, EmbeddingTokens = result.EmbeddingTokens }) with { ActiveVersion = v.Version },
                cancellationToken);
            if (claimed is null)
            {
                return await SkipAsync(message, result.ChunkCount, cancellationToken);
            }

            // Then the index. Everything else up to this version goes: older versions, and leftovers of this one when it has
            // fewer chunks than before. If a newer version has deleted these chunks by now, this fails and the retry is skipped.
            var written = Keys(document.Id, version.Version, result.ChunkCount);
            var old = before.Union(KnownKeys(claimed, version.Version)).Except(written).ToList();
            await index.SwitchAsync(written, old, cancellationToken);

            await UpdateAsync(message, (d, v) => With(d, v with { Status = DocumentStatus.Indexed, Error = null }), cancellationToken);
            return new ProcessResult(ProcessOutcome.Indexed);
        }
        catch (NotSupportedException)
        {
            return await RejectAsync($"{version.SourceType} documents can't be processed yet.");
        }
        catch (InvalidDataException)
        {
            return await RejectAsync("The file is damaged, protected with a password or not in the expected format.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The exception text can name internal endpoints, so the owner sees only its type. The full error is in the logs.
            await RecordErrorAsync($"Processing failed ({ex.GetType().Name}).");
            throw;
        }

        async Task<ProcessResult> RejectAsync(string error)
        {
            await RecordErrorAsync(error);
            return new ProcessResult(ProcessOutcome.Rejected, error);
        }

        Task RecordErrorAsync(string error) =>
            UpdateAsync(message, (d, v) => v.Status == DocumentStatus.Indexed ? null : With(d, v with { Error = error }), cancellationToken);
    }

    // The document was deleted or a newer version became active, maybe while this version was being indexed. Then nobody
    // else knows about the chunks that this attempt, or one that crashed, has written.
    private async Task<ProcessResult> SkipAsync(IngestDocumentMessage message, int chunkCount, CancellationToken cancellationToken)
    {
        var document = (await repository.GetAsync(message.DocumentId, cancellationToken))?.Document;
        if (document is null || document.IsDeleting || document.ActiveVersion > message.Version)
        {
            var older = message.Version > 1 ? await index.FindKeysAsync(message.DocumentId, message.Version - 1, cancellationToken) : [];
            var found = await index.FindKeysAsync(message.DocumentId, message.Version, cancellationToken);
            await index.SwitchAsync(
                [], [.. found.Except(older).Union(Keys(message.DocumentId, message.Version, chunkCount))], cancellationToken);
        }

        return new ProcessResult(ProcessOutcome.Skipped);
    }

    // The metadata goes last: as long as it is there, the delete can be repeated.
    private async Task<ProcessResult> DeleteAsync(IngestDocumentMessage message, CancellationToken cancellationToken)
    {
        var stored = await repository.GetAsync(message.DocumentId, cancellationToken);
        if (stored is not { Document.IsDeleting: true })
        {
            return new ProcessResult(ProcessOutcome.Skipped);
        }

        await index.SwitchAsync([], await KeysAsync(stored.Document, int.MaxValue, cancellationToken), cancellationToken);
        await files.DeleteAllAsync(message.DocumentId, cancellationToken);
        await repository.DeleteAsync(message.DocumentId, stored.ETag, cancellationToken);
        return new ProcessResult(ProcessOutcome.Deleted);
    }

    // The search finds chunks that the metadata doesn't know, for example after a crash. The metadata knows chunks that are
    // too new for the search to find.
    private async Task<IReadOnlyList<string>> KeysAsync(Document document, int maxVersion, CancellationToken cancellationToken) =>
        [.. (await index.FindKeysAsync(document.Id, maxVersion, cancellationToken)).Union(KnownKeys(document, maxVersion))];

    private static IEnumerable<string> KnownKeys(Document document, int maxVersion) =>
        document.Versions.Where(v => v.Version <= maxVersion).SelectMany(v => Keys(document.Id, v.Version, v.ChunkCount ?? 0));

    private static List<string> Keys(string documentId, int version, int count) =>
        [.. Enumerable.Range(0, count).Select(ordinal => ChunkKey.Create(documentId, version, ordinal))];

    // Reads the document, changes it and saves it, and starts over when someone else saved in between.
    // Returns null when there is nothing to change: no such document or version, or the change itself returned null.
    // A document that is being deleted counts as gone, except for the delete itself.
    private async Task<Document?> UpdateAsync(
        IngestDocumentMessage message,
        Func<Document, DocumentVersion, Document?> change,
        CancellationToken cancellationToken,
        bool isDeleting = false)
    {
        for (var attempt = 1; ; attempt++)
        {
            var stored = await repository.GetAsync(message.DocumentId, cancellationToken);
            if (stored?.Document.Versions.FirstOrDefault(v => v.Version == message.Version) is not { } version
                || stored.Document.IsDeleting != isDeleting
                || change(stored.Document, version) is not { } changed)
            {
                return null;
            }

            try
            {
                await repository.SaveAsync(changed, stored.ETag, cancellationToken);
                return changed;
            }
            catch (DocumentConflictException) when (attempt < MaxSaveAttempts)
            {
            }
        }
    }

    private static Document With(Document document, DocumentVersion changed) =>
        document with { Versions = [.. document.Versions.Select(v => v.Version == changed.Version ? changed : v)] };
}
