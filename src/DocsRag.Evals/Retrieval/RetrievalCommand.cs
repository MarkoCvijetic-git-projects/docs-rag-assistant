using System.Diagnostics;
using System.Globalization;
using Azure.Identity;
using DocsRag.Application.Ingestion;
using DocsRag.Application.Retrieval;
using DocsRag.Evals.Datasets;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Search;

namespace DocsRag.Evals.Retrieval;

/// <summary><c>retrieval</c>: recall@k, MRR and nDCG of the retriever on the answerable questions (#15).</summary>
public static class RetrievalCommand
{
    public static async Task<int> RunAsync(RunEnvironment env)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var datasetPath = env.Option("--dataset") ?? Path.Combine("evals", "datasets", "msdocs-qa-v1.jsonl");
        var dataset = EvalDataset.Load(datasetPath);
        var outFolder = env.Option("--out")
            ?? Path.Combine("artifacts", "evals", $"{startedAt:yyyyMMdd-HHmmss}-retrieval-{dataset.Name}");
        var chunkerDefaults = new FixedSizeChunkerOptions();
        var chunker = env.Option("--chunker")
            ?? $"fixed-size, {chunkerDefaults.MaxTokens} tokens, {chunkerDefaults.OverlapTokens} overlap";
        var indexName = RunEnvironment.Variable("DOCSRAG_INDEX", ChunkIndexSchema.DefaultIndexName);
        var embeddingDeployment = RunEnvironment.Variable("DOCSRAG_EMBEDDING_DEPLOYMENT", "embedding");
        var dimensions = new IngestionOptions().EmbeddingDimensions;

        var credential = new DefaultAzureCredential();
        var embeddings = new UsageRecordingEmbeddingGenerator(AzureOpenAIEmbeddings.Create(
            new Uri(RunEnvironment.Required("DOCSRAG_OPENAI_ENDPOINT")), embeddingDeployment, credential, dimensions));
        var retriever = AzureSearchRetriever.Create(
            new Uri(RunEnvironment.Required("DOCSRAG_SEARCH_ENDPOINT")), credential, embeddings, new RetrievalOptions(), indexName);

        Console.WriteLine($"{dataset.Name}: {dataset.Records.Count(r => r.ShouldAnswer)} answerable questions against {indexName}");

        var stopwatch = Stopwatch.StartNew();
        var evaluator = new RetrievalEvaluator(retriever, RunEnvironment.CorpusDocumentNames("corpus"));
        var questions = await evaluator.RunAsync(dataset.Records, result =>
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{result.Id}  section rank {result.Section.FirstHitRank?.ToString(CultureInfo.InvariantCulture) ?? "-",2}  document rank {result.Document.FirstHitRank?.ToString(CultureInfo.InvariantCulture) ?? "-",2}")));

        var (commit, dirty) = RunEnvironment.GitState();
        var report = RetrievalReport.Create(
            new RunInfo(
                startedAt,
                commit,
                dirty,
                dataset.Name,
                dataset.Sha256,
                indexName,
                chunker,
                retriever.Name,
                RankingMetrics.Depth,
                embeddings.ModelId ?? embeddingDeployment,
                dimensions,
                embeddings.InputTokens,
                stopwatch.Elapsed.TotalSeconds),
            questions);

        Directory.CreateDirectory(outFolder);
        await File.WriteAllTextAsync(Path.Combine(outFolder, "retrieval.json"), report.ToJson());
        await File.WriteAllTextAsync(Path.Combine(outFolder, "retrieval.md"), report.ToMarkdown());

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Section  recall@5 {report.Section.Recall5:0.000}  MRR {report.Section.Mrr:0.000}  nDCG@10 {report.Section.Ndcg10:0.000}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Document recall@5 {report.Document.Recall5:0.000}  MRR {report.Document.Mrr:0.000}  nDCG@10 {report.Document.Ndcg10:0.000}"));
        Console.WriteLine($"Written to {outFolder}");
        return 0;
    }
}
