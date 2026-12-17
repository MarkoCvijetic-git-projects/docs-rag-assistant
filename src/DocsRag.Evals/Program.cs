using System.Diagnostics;
using System.Globalization;
using Azure.Identity;
using DocsRag.Application.Ingestion;
using DocsRag.Application.Retrieval;
using DocsRag.Domain.Documents;
using DocsRag.Evals;
using DocsRag.Evals.Datasets;
using DocsRag.Evals.Retrieval;
using DocsRag.Infrastructure.Chunking;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Search;

const string Usage = """
    Usage: dotnet run --project src/DocsRag.Evals -- retrieval [options]

      --dataset <path>   default: evals/datasets/msdocs-qa-v1.jsonl
      --out <folder>     default: artifacts/evals/<timestamp>-retrieval-<dataset>
      --chunker <label>  how the index was built; default: the FixedSizeChunker defaults

    Environment: DOCSRAG_OPENAI_ENDPOINT, DOCSRAG_SEARCH_ENDPOINT (required),
                 DOCSRAG_EMBEDDING_DEPLOYMENT (default: embedding), DOCSRAG_INDEX (default: chunks-v1).
    Run from the repository root.
    """;

if (args.FirstOrDefault() != "retrieval")
{
    Console.Error.WriteLine(Usage);
    return 1;
}

var startedAt = DateTimeOffset.UtcNow;
var datasetPath = Option("--dataset") ?? Path.Combine("evals", "datasets", "msdocs-qa-v1.jsonl");
var dataset = EvalDataset.Load(datasetPath);
var outFolder = Option("--out")
    ?? Path.Combine("artifacts", "evals", $"{startedAt:yyyyMMdd-HHmmss}-retrieval-{dataset.Name}");
var chunkerDefaults = new FixedSizeChunkerOptions();
var chunker = Option("--chunker")
    ?? $"fixed-size, {chunkerDefaults.MaxTokens} tokens, {chunkerDefaults.OverlapTokens} overlap";
var indexName = Environment.GetEnvironmentVariable("DOCSRAG_INDEX") ?? ChunkIndexSchema.DefaultIndexName;
var embeddingDeployment = Environment.GetEnvironmentVariable("DOCSRAG_EMBEDDING_DEPLOYMENT") ?? "embedding";
var dimensions = new IngestionOptions().EmbeddingDimensions;

var credential = new DefaultAzureCredential();
var embeddings = new UsageRecordingEmbeddingGenerator(
    AzureOpenAIEmbeddings.Create(new Uri(Required("DOCSRAG_OPENAI_ENDPOINT")), embeddingDeployment, credential, dimensions));
var retriever = AzureSearchRetriever.Create(
    new Uri(Required("DOCSRAG_SEARCH_ENDPOINT")), credential, embeddings, new RetrievalOptions(), indexName);

Console.WriteLine($"{dataset.Name}: {dataset.Records.Count(r => r.ShouldAnswer)} answerable questions against {indexName}");

var stopwatch = Stopwatch.StartNew();
var evaluator = new RetrievalEvaluator(retriever, CorpusDocumentNames("corpus"));
var questions = await evaluator.RunAsync(dataset.Records, result =>
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"{result.Id}  section rank {result.Section.FirstHitRank?.ToString(CultureInfo.InvariantCulture) ?? "-",2}  document rank {result.Document.FirstHitRank?.ToString(CultureInfo.InvariantCulture) ?? "-",2}")));

var (commit, dirty) = GitState();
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

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Set the {name} environment variable.");

static Dictionary<string, string> CorpusDocumentNames(string corpusRoot) =>
    Directory.Exists(corpusRoot)
        ? Directory.GetFiles(corpusRoot, "*.md", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(corpusRoot, file).Replace('\\', '/'))
            .ToDictionary(DocumentId.FromName, name => name)
        : [];

static (string Commit, bool Dirty) GitState()
{
    try
    {
        return (Git("rev-parse --short=12 HEAD"), Git("status --porcelain").Length > 0);
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
    {
        return ("unknown", false);
    }

    static string Git(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("git", arguments) { RedirectStandardOutput = true })
            ?? throw new InvalidOperationException("git did not start.");
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {arguments} failed.");
    }
}
