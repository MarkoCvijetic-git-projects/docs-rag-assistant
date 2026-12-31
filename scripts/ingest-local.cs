// Indexes a local folder of Markdown files into Azure AI Search (#10): parse → chunk → embed → upload,
// through the same DocumentIngestor the Azure Function will use (M3).
//
// Run from the repo root (a .NET 10 file-based app):
//   dotnet run scripts/ingest-local.cs -- corpus/caf --dry-run    parse, chunk and count tokens; no Azure calls
//   dotnet run scripts/ingest-local.cs -- corpus/caf              index into Azure (needs the dev resources, #7)
//
// Settings come from environment variables, so no endpoint is committed:
//   DOCSRAG_OPENAI_ENDPOINT       Bicep output openaiEndpoint, e.g. https://<name>.openai.azure.com/
//   DOCSRAG_SEARCH_ENDPOINT       Bicep output searchEndpoint, e.g. https://<name>.search.windows.net
//   DOCSRAG_EMBEDDING_DEPLOYMENT  default: embedding
//   DOCSRAG_INDEX                 default: chunks-v1
//   DOCSRAG_CORPUS                default: msdocs
//
// Authentication is Entra ID only (no keys): DefaultAzureCredential picks up `az login`. The signed-in user needs
// the roles infra/main.bicep grants to developerPrincipalId (OpenAI User, Search Index Data Contributor,
// Search Service Contributor).

#:project ../src/DocsRag.Infrastructure/DocsRag.Infrastructure.csproj
#:package Azure.Identity

using System.Diagnostics;
using Azure.Identity;
using DocsRag.Application.Ingestion;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Parsing;
using DocsRag.Infrastructure.Search;
using Microsoft.Extensions.AI;

if (args.Length == 0 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: dotnet run scripts/ingest-local.cs -- <folder> [--dry-run]");
    return 1;
}

var folder = Path.GetFullPath(args[0]);
var dryRun = args.Contains("--dry-run");
var corpus = Environment.GetEnvironmentVariable("DOCSRAG_CORPUS") ?? "msdocs";
var options = new IngestionOptions();

IEmbeddingGenerator<string, Embedding<float>> embeddings;
IChunkIndex index;

if (dryRun)
{
    // Stand-ins that count instead of calling Azure: shows chunk counts and the tokens a real run would embed.
    embeddings = new CountingEmbeddingGenerator();
    index = new NullChunkIndex();
}
else
{
    var credential = new DefaultAzureCredential();
    embeddings = AzureOpenAIEmbeddings.Create(
        new Uri(Required("DOCSRAG_OPENAI_ENDPOINT")),
        Environment.GetEnvironmentVariable("DOCSRAG_EMBEDDING_DEPLOYMENT") ?? "embedding",
        credential,
        options.EmbeddingDimensions);
    index = AzureSearchChunkIndex.Create(
        new Uri(Required("DOCSRAG_SEARCH_ENDPOINT")),
        credential,
        Environment.GetEnvironmentVariable("DOCSRAG_INDEX") ?? ChunkIndexSchema.DefaultIndexName);
}

var chunker = new FixedSizeChunker(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions());
var ingestor = new DocumentIngestor([new MarkdownDocumentParser()], chunker, embeddings, index, options);

await index.EnsureCreatedAsync();

// Files are processed in a fixed order, so two runs log the same sequence and are easy to compare.
var files = Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
var root = Path.GetDirectoryName(folder)!;
int totalChunks = 0, failed = 0;
long totalTokens = 0;
var stopwatch = Stopwatch.StartNew();

foreach (var file in files)
{
    // "caf/ready/landing-zone/index.md": the same name on every machine, so the same document ID and chunk keys.
    // Re-running the script overwrites the same index entries instead of adding duplicates.
    var name = Path.GetRelativePath(root, file).Replace('\\', '/');
    var command = new IngestDocumentCommand(
        DocumentId.FromName(name), Version: 1, Path.GetFileName(file), SourceType.Markdown, [AccessGroups.Everyone], corpus);

    try
    {
        await using var stream = File.OpenRead(file);
        var result = await ingestor.IngestAsync(command, stream);
        totalChunks += result.ChunkCount;
        totalTokens += result.EmbeddingTokens ?? 0;
        Console.WriteLine($"{result.ChunkCount,4} chunks  {name}");
    }
    catch (Exception ex) when (!dryRun)
    {
        // One bad file must not stop the run: report it and continue. The exit code tells CI that something failed.
        failed++;
        Console.Error.WriteLine($"FAILED  {name}: {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"{files.Length} files, {totalChunks} chunks, {totalTokens:N0} embedding tokens, {failed} failed, {stopwatch.Elapsed:mm\\:ss}" + (dryRun ? " (dry run)" : ""));
return failed == 0 ? 0 : 1;

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Set the {name} environment variable (see the comment at the top of this script).");

// Dry-run embedding generator: counts tokens with the model's own tokenizer and returns empty vectors.
sealed class CountingEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var inputs = values.ToList();
        var result = new GeneratedEmbeddings<Embedding<float>>(inputs.Select(_ => new Embedding<float>(new float[options?.Dimensions ?? 0])))
        {
            Usage = new UsageDetails { InputTokenCount = inputs.Sum(text => (long)EmbeddingTokenizer.Instance.CountTokens(text)) },
        };
        return Task.FromResult(result);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

sealed class NullChunkIndex : IChunkIndex
{
    public Task EnsureCreatedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UpsertAsync(IReadOnlyList<IndexedChunk> chunks, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<string>> FindKeysAsync(string documentId, int maxVersion, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task SwitchAsync(IReadOnlyCollection<string> activate, IReadOnlyCollection<string> delete, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
