using Azure.Identity;
using DocsRag.Application.Chat;
using DocsRag.Application.Ingestion;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Parsing;
using DocsRag.Infrastructure.Search;

namespace DocsRag.SmokeTests;

public sealed class SmokeCorpusFixture : IAsyncLifetime
{
    public const string Corpus = "smoke";

    private static readonly TimeSpan IndexingTimeout = TimeSpan.FromSeconds(60);

    private AzureSearchChunkIndex? _index;

    public bool IsConfigured => Handler is not null;

    public AskQuestionHandler? Handler { get; private set; }

    public IReadOnlyDictionary<string, string> DocumentIds { get; private set; } = new Dictionary<string, string>();

    public string IndexName { get; } = $"smoke-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";

    public async ValueTask InitializeAsync()
    {
        var settings = SmokeSettings.FromEnvironment();
        if (settings is null)
        {
            return;
        }

        var credential = new DefaultAzureCredential();
        var ingestionOptions = new IngestionOptions();
        var embeddings = AzureOpenAIEmbeddings.Create(
            settings.OpenAIEndpoint, settings.EmbeddingDeployment, credential, ingestionOptions.EmbeddingDimensions);

        _index = AzureSearchChunkIndex.Create(settings.SearchEndpoint, credential, IndexName);
        await _index.EnsureCreatedAsync();

        var ingestor = new DocumentIngestor(
            [new MarkdownDocumentParser()],
            new FixedSizeChunker(EmbeddingTokenizer.Instance, new FixedSizeChunkerOptions()),
            embeddings,
            _index,
            ingestionOptions);

        var ids = new Dictionary<string, string>();
        var chunkCount = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Documents"), "*.md").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            var documentId = DocumentId.FromName($"smoke/{name}");
            ids[name] = documentId;

            await using var stream = File.OpenRead(file);
            var result = await ingestor.IngestAsync(
                new IngestDocumentCommand(documentId, 1, name, SourceType.Markdown, [AccessGroups.Everyone], Corpus),
                stream);
            chunkCount += result.ChunkCount;
        }

        DocumentIds = ids;

        var retriever = AzureSearchRetriever.Create(settings.SearchEndpoint, credential, embeddings, new RetrievalOptions(), IndexName);
        await WaitUntilSearchableAsync(retriever, chunkCount);

        Handler = new AskQuestionHandler(
            retriever,
            AzureOpenAIChat.Create(settings.OpenAIEndpoint, settings.ChatDeployment, credential),
            AnswerPrompt.Load(),
            new AnswerOptions());
    }

    public async ValueTask DisposeAsync()
    {
        if (_index is not null)
        {
            await _index.DeleteIndexAsync();
        }
    }

    private static async Task WaitUntilSearchableAsync(IRetriever retriever, int expectedChunks)
    {
        var query = new RetrievalQuery("Orbis Labs", [], RetrievalQuery.MaxTopK);
        var deadline = DateTime.UtcNow + IndexingTimeout;

        while (true)
        {
            var found = await retriever.RetrieveAsync(query);
            if (found.Count >= expectedChunks)
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Only {found.Count} of {expectedChunks} chunks were searchable after {IndexingTimeout.TotalSeconds} s.");
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}
