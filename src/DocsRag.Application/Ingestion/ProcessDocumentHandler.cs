using DocsRag.Application.Documents;
using DocsRag.Domain.Documents;

namespace DocsRag.Application.Ingestion;

public enum ProcessOutcome
{
    /// <summary>The version is in the search index.</summary>
    Indexed,

    /// <summary>Nothing to do: the document was deleted, or this version is already indexed.</summary>
    Skipped,

    /// <summary>The file can't be processed, and trying again would not change that.</summary>
    Rejected,
}

public sealed record ProcessResult(ProcessOutcome Outcome, string? Error = null);

/// <summary>
/// Processes one queued document version: <c>Pending</c> → <c>Processing</c> → <c>Indexed</c> (SPEC §8.2).
/// <para>
/// A message can arrive more than once, so every step is safe to repeat: an indexed version is skipped, and indexing
/// again overwrites the same chunks, because their keys are deterministic (SPEC §9.4).
/// </para>
/// <para>
/// A failed attempt only records the error. The version becomes <c>Failed</c> in <see cref="MarkFailedAsync"/>, when the
/// message has reached the dead-letter queue. That also covers a worker that crashed and never got to report anything.
/// </para>
/// </summary>
public sealed class ProcessDocumentHandler(IDocumentRepository repository, IDocumentFileStore files, DocumentIngestor ingestor)
{
    private const string Corpus = "company";
    private const int MaxSaveAttempts = 5;

    public async Task<ProcessResult> HandleAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var document = await UpdateAsync(
            message,
            (d, v) => v.Status == DocumentStatus.Indexed ? null : With(d, v with { Status = DocumentStatus.Processing, Error = null }),
            cancellationToken);
        if (document is null)
        {
            return new ProcessResult(ProcessOutcome.Skipped);
        }

        var version = document.Versions.Single(v => v.Version == message.Version);

        // Answers must never mix two versions (FR-3). While another version is active, this one is indexed as inactive,
        // so retrieval can't return it. Switching to the new version is #21.
        var isActive = document.ActiveVersion is null || document.ActiveVersion == version.Version;

        try
        {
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

            await UpdateAsync(
                message,
                (d, v) => isActive && d.ActiveVersion is { } active && active != v.Version
                    // Two first versions were processed at the same time and the other one finished first.
                    // The retry reads the new state and indexes this one again, as inactive.
                    ? throw new DocumentConflictException(d.Id)
                    : With(d, v with
                    {
                        Status = DocumentStatus.Indexed,
                        Error = null,
                        ChunkCount = result.ChunkCount,
                        EmbeddingTokens = result.EmbeddingTokens,
                    }) with
                    { ActiveVersion = isActive ? v.Version : d.ActiveVersion },
                cancellationToken);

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

    /// <summary>Marks a version whose message was dead-lettered as <c>Failed</c> (FR-6), with the last recorded error.</summary>
    public Task MarkFailedAsync(IngestDocumentMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        return UpdateAsync(
            message,
            (d, v) => v.Status == DocumentStatus.Indexed
                ? null
                : With(d, v with { Status = DocumentStatus.Failed, Error = v.Error ?? "Processing stopped before it finished." }),
            cancellationToken);
    }

    // Reads the document, changes it and saves it, and starts over when someone else saved in between.
    // Returns null when there is nothing to change: no such document or version, or the change itself returned null.
    private async Task<Document?> UpdateAsync(
        IngestDocumentMessage message, Func<Document, DocumentVersion, Document?> change, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var stored = await repository.GetAsync(message.DocumentId, cancellationToken);
            if (stored?.Document.Versions.FirstOrDefault(v => v.Version == message.Version) is not { } version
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
