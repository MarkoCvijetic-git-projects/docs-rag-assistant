using System.Security.Cryptography;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;

namespace DocsRag.Application.Documents;

/// <summary>Who is calling. A fixed local user until Entra ID authentication (#27).</summary>
public sealed record Caller(string UserId, IReadOnlyList<string> Groups);

/// <summary>
/// An upload. With a document ID it adds a version to that document, and the groups are empty or the document's current
/// ones; without an ID it creates a document, and the groups are required. The content must be seekable, because it is
/// checked, hashed and then stored.
/// </summary>
public sealed record UploadDocument(
    string FileName, string? ContentType, Stream Content, IReadOnlyList<string> AllowedGroups, string? DocumentId);

public enum UploadOutcome
{
    /// <summary>A new document or version was stored, with status <see cref="DocumentStatus.Pending"/>.</summary>
    Accepted,

    /// <summary>The file is identical to the latest version, so nothing was stored.</summary>
    Unchanged,

    Invalid,
    NotFound,
    NotOwner,
    Conflict,
}

/// <summary>Outcome of an upload. Field and error say what is wrong when it is <see cref="UploadOutcome.Invalid"/>.</summary>
public sealed record UploadResult(UploadOutcome Outcome, Document? Document = null, string? Field = null, string? Error = null);

/// <summary>Upload use case (SPEC §5.2): check the file and groups, store the original, then the metadata as <c>Pending</c>, and queue it.</summary>
public sealed class UploadDocumentHandler(
    IDocumentRepository repository, IDocumentFileStore files, IIngestionQueue queue, TimeProvider time)
{
    public async Task<UploadResult> HandleAsync(UploadDocument upload, Caller caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(caller);

        StoredDocument? stored = null;
        if (upload.DocumentId is { } id)
        {
            stored = await repository.GetAsync(id, cancellationToken);
            if (stored is null || stored.Document.IsDeleting || !stored.Document.IsVisibleTo(caller.Groups))
            {
                return new UploadResult(UploadOutcome.NotFound);
            }

            if (stored.Document.OwnerUserId != caller.UserId)
            {
                return new UploadResult(UploadOutcome.NotOwner);
            }
        }

        var groups = upload.AllowedGroups.Select(g => g.Trim().ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToList();
        if (GroupError(groups, stored?.Document, caller) is { } groupError)
        {
            return new UploadResult(UploadOutcome.Invalid, Field: "allowedGroups", Error: groupError);
        }

        var (sourceType, contentType, fileError) = await UploadedFile.CheckAsync(
            upload.FileName, upload.ContentType, upload.Content, cancellationToken);
        if (fileError is not null)
        {
            return new UploadResult(UploadOutcome.Invalid, Field: "file", Error: fileError);
        }

        upload.Content.Position = 0;
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(upload.Content, cancellationToken));

        // Uploading a failed file again is a retry, so only a version that didn't fail makes the upload a no-op.
        if (stored?.Document.Latest is { } latest && latest.ContentHash == hash && latest.Status != DocumentStatus.Failed)
        {
            // Still pending can also mean that the message was never sent, because the API stopped right after saving.
            // Queueing it again repairs that, and a second message for the same version does no harm.
            if (latest.Status == DocumentStatus.Pending)
            {
                await queue.EnqueueAsync(new IngestDocumentMessage(stored.Document.Id, latest.Version), cancellationToken);
            }

            return new UploadResult(UploadOutcome.Unchanged, stored.Document);
        }

        var now = time.GetUtcNow();
        var documentId = stored?.Document.Id ?? DocumentId.New();
        var number = (stored?.Document.Latest.Version ?? 0) + 1;
        var fileName = UploadedFile.SafeName(upload.FileName);

        // The hash is in the path because two uploads can race for the same version number. Only one of them wins the
        // metadata write below, and the other must not have replaced the winner's file.
        var version = new DocumentVersion(
            number, fileName, $"{documentId}/v{number}-{hash[..16]}/{fileName}", contentType, sourceType,
            upload.Content.Length, hash, DocumentStatus.Pending, now);

        var document = stored is null
            ? new Document(documentId, Path.GetFileNameWithoutExtension(fileName), caller.UserId, groups, [version], now)
            : stored.Document with { Versions = [.. stored.Document.Versions, version] };

        // File first: if the second write fails, a file without metadata is only wasted space,
        // while metadata without a file would be a document that can never be processed.
        upload.Content.Position = 0;
        await files.SaveAsync(version.BlobPath, upload.Content, contentType, cancellationToken);

        try
        {
            await repository.SaveAsync(document, stored?.ETag, cancellationToken);
        }
        catch (DocumentConflictException)
        {
            return new UploadResult(UploadOutcome.Conflict);
        }

        try
        {
            await queue.EnqueueAsync(new IngestDocumentMessage(documentId, number), cancellationToken);
        }
        catch
        {
            // Nobody will process this version, so it must not wait as Pending. The error still reaches the caller and the
            // logs. Not cancellable: a client that disconnects is one way to get here.
            await MarkNotQueuedAsync(documentId, number);
            throw;
        }

        return new UploadResult(UploadOutcome.Accepted, document);
    }

    private async Task MarkNotQueuedAsync(string documentId, int number)
    {
        if (await repository.GetAsync(documentId, CancellationToken.None) is not { } stored
            || stored.Document.Latest is not { Status: DocumentStatus.Pending } latest || latest.Version != number)
        {
            return;
        }

        var failed = latest with { Status = DocumentStatus.Failed, Error = "The document couldn't be queued. Upload it again." };
        try
        {
            await repository.SaveAsync(
                stored.Document with { Versions = [.. stored.Document.Versions.SkipLast(1), failed] }, stored.ETag, CancellationToken.None);
        }
        catch (DocumentConflictException)
        {
            // Another request changed the document; its state is newer than this one.
        }
    }

    private static string? GroupError(List<string> groups, Document? existing, Caller caller)
    {
        if (existing is not null)
        {
            // Every chunk carries a copy of the groups (ADR-0002). Changing them only here would leave the indexed
            // chunks visible to the old groups, so it is refused until chunks can be updated too.
            return groups.Count == 0 || groups.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(existing.AllowedGroups)
                ? null
                : "The groups of an existing document can't be changed by uploading a new version.";
        }

        if (groups.Count == 0)
        {
            return $"Choose at least one group, or '{AccessGroups.Everyone}'.";
        }

        // One message for "not a group" and "not your group", so the API doesn't reveal which groups exist.
        var own = caller.Groups.Append(AccessGroups.Everyone).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return groups.Find(g => !own.Contains(g)) is { } foreign ? $"You are not a member of the group '{foreign}'." : null;
    }
}
