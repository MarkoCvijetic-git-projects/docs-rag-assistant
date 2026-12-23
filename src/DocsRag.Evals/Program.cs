using DocsRag.Evals;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Experiments;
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

    record      adds a row to the results table in docs/evals (#17); reads files only, no Azure
      --name <label>       what the experiment is, e.g. "M1 baseline"
      --retrieval <path>   retrieval.json of a retrieval run
      --answers <path>     answers.json of an answers run on the same commit and index
      --cost <usd>         optional; what the runs cost, at current prices
      --log <path>         default: docs/evals/README.md

    Environment: DOCSRAG_OPENAI_ENDPOINT, DOCSRAG_SEARCH_ENDPOINT (required, except for record),
                 DOCSRAG_EMBEDDING_DEPLOYMENT (default: embedding), DOCSRAG_CHAT_DEPLOYMENT (default: chat),
                 DOCSRAG_JUDGE_DEPLOYMENT (default: judge), DOCSRAG_INDEX (default: chunks-v1).
    Run from the repository root.
    """;

var env = new RunEnvironment(args);

return args.FirstOrDefault() switch
{
    "retrieval" => await RetrievalCommand.RunAsync(env),
    "answers" => await AnswersCommand.RunAsync(env),
    "record" => await RecordCommand.RunAsync(env),
    _ => PrintUsage(),
};

static int PrintUsage()
{
    Console.Error.WriteLine(Usage);
    return 1;
}
