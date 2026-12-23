using System.Diagnostics;
using System.Globalization;
using Azure.Identity;
using DocsRag.Application.Chat;
using DocsRag.Application.Ingestion;
using DocsRag.Application.Retrieval;
using DocsRag.Evals.Datasets;
using DocsRag.Infrastructure.Models;
using DocsRag.Infrastructure.Search;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Reporting.Storage;

namespace DocsRag.Evals.Answers;

/// <summary><c>answers</c>: refusal accuracy and LLM-judge scores of the full answer pipeline (#16).</summary>
public static class AnswersCommand
{
    public static async Task<int> RunAsync(RunEnvironment env)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var datasetPaths = env.Options("--dataset") is { Count: > 0 } given
            ? given
            : [Path.Combine("evals", "datasets", "msdocs-qa-v1.jsonl"), Path.Combine("evals", "datasets", "unanswerable-v1.jsonl")];
        var datasets = datasetPaths.Select(EvalDataset.Load).ToList();
        var outFolder = env.Option("--out")
            ?? Path.Combine("artifacts", "evals", $"{startedAt:yyyyMMdd-HHmmss}-answers");
        var caching = !env.Flag("--no-cache");

        var indexName = RunEnvironment.Variable("DOCSRAG_INDEX", ChunkIndexSchema.DefaultIndexName);
        var chatDeployment = RunEnvironment.Variable("DOCSRAG_CHAT_DEPLOYMENT", "chat");
        var judgeDeployment = RunEnvironment.Variable("DOCSRAG_JUDGE_DEPLOYMENT", "judge");
        var embeddingDeployment = RunEnvironment.Variable("DOCSRAG_EMBEDDING_DEPLOYMENT", "embedding");
        var openai = new Uri(RunEnvironment.Required("DOCSRAG_OPENAI_ENDPOINT"));
        var search = new Uri(RunEnvironment.Required("DOCSRAG_SEARCH_ENDPOINT"));

        var credential = new DefaultAzureCredential();
        var embeddings = AzureOpenAIEmbeddings.Create(openai, embeddingDeployment, credential, new IngestionOptions().EmbeddingDimensions);
        var retriever = new RecordingRetriever(
            AzureSearchRetriever.Create(search, credential, embeddings, new RetrievalOptions(), indexName));

        // Answers and judge responses are cached on disk (SPEC §13.3). The recording clients sit inside the cache,
        // so their token counts are what this run actually paid for.
        var storage = Path.Combine("artifacts", "evals", "aieval");
        var chat = new UsageRecordingChatClient(AzureOpenAIChat.Create(openai, chatDeployment, credential));
        var judge = new UsageRecordingChatClient(AzureOpenAIChat.Create(openai, judgeDeployment, credential));
        IChatClient answerClient = chat;
        if (caching)
        {
            var cache = await new DiskBasedResponseCacheProvider(storage).GetCacheAsync("answers", chatDeployment);
            answerClient = new DistributedCachingChatClient(chat, cache) { CacheKeyAdditionalValues = [chatDeployment] };
        }

        var options = new AnswerOptions();
        var handler = new AskQuestionHandler(retriever, answerClient, AnswerPrompt.Load(options.PromptVersion), options);
        var reporting = DiskBasedReportingConfiguration.Create(
            storageRootPath: storage,
            evaluators: LlmAnswerJudge.Evaluators(),
            chatConfiguration: new ChatConfiguration(judge),
            enableResponseCaching: caching,
            executionName: $"{startedAt:yyyyMMdd-HHmmss}");

        var records = datasets.SelectMany(d => d.Records).ToList();
        Console.WriteLine($"{string.Join(", ", datasets.Select(d => d.Name))}: {records.Count} questions against {indexName}, judge '{judgeDeployment}', cache {(caching ? "on" : "off")}");

        var stopwatch = Stopwatch.StartNew();
        var evaluator = new AnswerEvaluator(handler, retriever, new LlmAnswerJudge(reporting));
        var questions = await evaluator.RunAsync(records, result => Console.WriteLine(Line(result)));

        var (commit, dirty) = RunEnvironment.GitState();
        var report = AnswerReport.Create(
            new AnswerRunInfo(
                startedAt,
                commit,
                dirty,
                [.. datasets.Select(d => new DatasetInfo(d.Name, d.Sha256))],
                indexName,
                retriever.Name,
                options.PromptVersion,
                chat.ModelId ?? chatDeployment,
                options.ReasoningEffort.ToString(),
                judge.ModelId ?? judgeDeployment,
                chat.InputTokens,
                chat.OutputTokens,
                judge.InputTokens,
                judge.OutputTokens,
                caching,
                stopwatch.Elapsed.TotalSeconds),
            questions);

        Directory.CreateDirectory(outFolder);
        await File.WriteAllTextAsync(Path.Combine(outFolder, "answers.json"), report.ToJson());
        await File.WriteAllTextAsync(Path.Combine(outFolder, "answers.md"), report.ToMarkdown());

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Refusal accuracy {report.Refusal.Accuracy:0.000}  false refusals {report.Refusal.FalseRefusals}  unwarranted answers {report.Refusal.UnwarrantedAnswers}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Groundedness {report.Judge.Groundedness:0.00}  relevance {report.Judge.Relevance:0.00}  equivalence {report.Judge.Equivalence:0.00}  completeness {report.Judge.Completeness:0.00}  citation accuracy {report.Judge.CitationAccuracy:0.000}"));
        Console.WriteLine($"Written to {outFolder}");
        return 0;
    }

    private static string Line(AnswerQuestionResult result)
    {
        var scores = result.Scores is { } s
            ? string.Create(CultureInfo.InvariantCulture, $"  groundedness {s.Groundedness?.ToString("0", CultureInfo.InvariantCulture) ?? "-"}  citations {s.CitationsSupported}/{s.CitationsChecked}")
            : string.Empty;
        return $"{result.Id,-11} {result.Verdict,-17}{scores}";
    }
}
