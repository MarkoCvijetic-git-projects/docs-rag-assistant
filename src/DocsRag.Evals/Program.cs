using DocsRag.Evals;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Retrieval;

const string Usage = """
    Usage: dotnet run --project src/DocsRag.Evals -- <command> [options]

    retrieval   recall@k, MRR and nDCG of the retriever (#15)
      --dataset <path>   default: evals/datasets/msdocs-qa-v1.jsonl
      --out <folder>     default: artifacts/evals/<timestamp>-retrieval-<dataset>
      --chunker <label>  how the index was built; default: the FixedSizeChunker defaults

    answers     refusal accuracy and LLM-judge scores of the answers (#16)
      --dataset <path>   repeatable; default: msdocs-qa-v1.jsonl and unanswerable-v1.jsonl
      --out <folder>     default: artifacts/evals/<timestamp>-answers
      --no-cache         call the models even when a cached response exists

    Environment: DOCSRAG_OPENAI_ENDPOINT, DOCSRAG_SEARCH_ENDPOINT (required),
                 DOCSRAG_EMBEDDING_DEPLOYMENT (default: embedding), DOCSRAG_CHAT_DEPLOYMENT (default: chat),
                 DOCSRAG_JUDGE_DEPLOYMENT (default: judge), DOCSRAG_INDEX (default: chunks-v1).
    Run from the repository root.
    """;

var env = new RunEnvironment(args);

return args.FirstOrDefault() switch
{
    "retrieval" => await RetrievalCommand.RunAsync(env),
    "answers" => await AnswersCommand.RunAsync(env),
    _ => PrintUsage(),
};

static int PrintUsage()
{
    Console.Error.WriteLine(Usage);
    return 1;
}
