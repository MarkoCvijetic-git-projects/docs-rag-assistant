using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using DocsRag.Application.Documents;

namespace DocsRag.Infrastructure.Documents;

/// <summary><see cref="IDocumentFileStore"/> on the <c>documents</c> blob container.</summary>
public sealed class BlobDocumentFileStore(BlobContainerClient container) : IDocumentFileStore
{
    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var options = new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } };
        await container.GetBlobClient(path).UploadAsync(content, options, cancellationToken);
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
        container.GetBlobClient(path).OpenReadAsync(cancellationToken: cancellationToken);

    public async Task DeleteAllAsync(string documentId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(documentId); // an empty prefix would match every document

        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = documentId + "/" }, cancellationToken))
        {
            await container.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
        }
    }
}
