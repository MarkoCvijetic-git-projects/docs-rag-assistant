using DocsRag.Application.Documents;
using DocsRag.Domain.Documents;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace DocsRag.Api.Documents;

public sealed record UploadResponse(string Id, int Version, string Status);

/// <param name="Queued">Number of documents that will be indexed again.</param>
public sealed record ReindexResponse(int Queued);

public sealed record DocumentListResponse(IReadOnlyList<DocumentResponse> Items, string? ContinuationToken);

/// <summary>Metadata of a document, with the state of its latest version. The blob path stays internal.</summary>
public sealed record DocumentResponse(
    string Id,
    string Title,
    IReadOnlyList<string> AllowedGroups,
    int Version,
    int? ActiveVersion,
    string Status,
    string? Error,
    string FileName,
    long SizeBytes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UploadedAt)
{
    public static DocumentResponse From(Document document) => new(
        document.Id,
        document.Title,
        document.AllowedGroups,
        document.Latest.Version,
        document.ActiveVersion,
        document.Latest.Status.ToString(),
        document.Latest.Error,
        document.Latest.FileName,
        document.Latest.SizeBytes,
        document.CreatedAt,
        document.Latest.UploadedAt);
}

public static class DocumentEndpoints
{
    private const int MaxPageSize = 100;

    /// <summary>Maps the document endpoints (SPEC §7). They have no authentication before #27, so map them in Development only.</summary>
    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/documents");

        group.MapPost("/", UploadAsync)
            .WithName("UploadDocument")
            .WithSummary("Uploads a document, or a new version of one. Processing is asynchronous.")
            .Produces<UploadResponse>(StatusCodes.Status202Accepted)
            .Produces<UploadResponse>()
            .ProducesValidationProblem()
            // Antiforgery protects cookie sign-in. This API will use bearer tokens, which a browser never sends by itself.
            .DisableAntiforgery();

        group.MapGet("/", ListAsync)
            .WithName("ListDocuments")
            .WithSummary("Lists the documents the caller may see, newest first.")
            .Produces<DocumentListResponse>()
            .ProducesValidationProblem();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetDocument")
            .WithSummary("Metadata and processing status of a document.")
            .Produces<DocumentResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteDocument")
            .WithSummary("Deletes a document, its files and its chunks. The document has status Deleting until that is done, and then gives 404.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapPost("/api/admin/reindex", async (ReindexDocumentsHandler handler, CancellationToken cancellationToken) =>
                TypedResults.Accepted((string?)null, new ReindexResponse(await handler.HandleAsync(cancellationToken))))
            .WithName("ReindexDocuments")
            .WithSummary("Queues the active version of every document to be parsed, chunked and embedded again.");

        return app;
    }

    private static async Task<IResult> UploadAsync(
        IFormFile? file,
        [FromForm] StringValues? allowedGroups,
        [FromForm] string? documentId,
        UploadDocumentHandler handler,
        Caller caller,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Invalid("file", "The file is required.");
        }

        Guid id = default;
        if (!string.IsNullOrEmpty(documentId) && !Guid.TryParse(documentId, out id))
        {
            return Invalid("documentId", "The document ID must be a GUID.");
        }

        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(
            new UploadDocument(
                file.FileName, file.ContentType, content, [.. (allowedGroups ?? default).OfType<string>()],
                string.IsNullOrEmpty(documentId) ? null : id.ToString("D")),
            caller,
            cancellationToken);

        return result.Outcome switch
        {
            UploadOutcome.Accepted => TypedResults.Accepted($"/api/documents/{result.Document!.Id}", Response(result.Document)),
            UploadOutcome.Unchanged => TypedResults.Ok(Response(result.Document!)),
            UploadOutcome.Invalid => Invalid(result.Field!, result.Error!),
            UploadOutcome.NotFound => NotFound(),
            UploadOutcome.NotOwner => NotOwner(),
            _ => Conflict(),
        };

        static UploadResponse Response(Document document) =>
            new(document.Id, document.Latest.Version, document.Latest.Status.ToString());
    }

    private static async Task<IResult> ListAsync(
        string? status,
        int? limit,
        string? continuationToken,
        IDocumentRepository repository,
        Caller caller,
        CancellationToken cancellationToken)
    {
        DocumentStatus? wanted = null;
        if (!string.IsNullOrEmpty(status))
        {
            var name = Enum.GetNames<DocumentStatus>().FirstOrDefault(n => n.Equals(status, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                return Invalid("status", $"The status must be one of: {string.Join(", ", Enum.GetNames<DocumentStatus>())}.");
            }

            wanted = Enum.Parse<DocumentStatus>(name);
        }

        if (limit is < 1 or > MaxPageSize)
        {
            return Invalid("limit", $"The limit must be between 1 and {MaxPageSize}.");
        }

        try
        {
            var page = await repository.ListAsync(
                caller.Groups, wanted, limit ?? 50, string.IsNullOrEmpty(continuationToken) ? null : continuationToken, cancellationToken);
            return TypedResults.Ok(new DocumentListResponse([.. page.Items.Select(DocumentResponse.From)], page.ContinuationToken));
        }
        catch (InvalidContinuationTokenException ex)
        {
            return Invalid("continuationToken", ex.Message);
        }
    }

    private static async Task<IResult> GetAsync(Guid id, IDocumentRepository repository, Caller caller, CancellationToken cancellationToken)
    {
        // A document the caller may not see gives the same 404 as one that doesn't exist, so its existence isn't revealed.
        var stored = await repository.GetAsync(id.ToString("D"), cancellationToken);
        return stored is not null && stored.Document.IsVisibleTo(caller.Groups)
            ? TypedResults.Ok(DocumentResponse.From(stored.Document))
            : NotFound();
    }

    private static async Task<IResult> DeleteAsync(Guid id, DeleteDocumentHandler handler, Caller caller, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id.ToString("D"), caller, cancellationToken) switch
        {
            DeleteOutcome.Accepted => TypedResults.Accepted($"/api/documents/{id:D}"),
            DeleteOutcome.NotFound => NotFound(),
            DeleteOutcome.NotOwner => NotOwner(),
            _ => Conflict(),
        };

    private static IResult Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static IResult NotFound() =>
        TypedResults.Problem("The document doesn't exist.", statusCode: StatusCodes.Status404NotFound);

    private static IResult NotOwner() =>
        TypedResults.Problem("Only the owner can change this document.", statusCode: StatusCodes.Status403Forbidden);

    private static IResult Conflict() =>
        TypedResults.Problem("The document was changed by another request. Try again.", statusCode: StatusCodes.Status409Conflict);
}
