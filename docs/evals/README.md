# Eval results

One row per experiment (SPEC §13.3), so every change to chunking, retrieval, prompt or model can be compared with the ones before it. What the metrics mean and how the runs work is in [evals/README.md](../../evals/README.md).

## Results

| Date | Experiment | Commit | Configuration | Recall@5 | MRR | nDCG@10 | Groundedness | Relevance | Equivalence | Completeness | Citations | Refusal | Tokens (chat / judge) | Cost |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
<!-- experiments:end -->

**No run is recorded yet.** The M1 baseline needs the Azure models and the indexed corpus. Until it is recorded, there are no numbers to compare against.

- Retrieval metrics are at section level. Groundedness to completeness are judge averages from 1 to 5. Citations and refusal are shares.
- `-` means there is no value: the judge gave no score, or the cost wasn't entered.
- Tokens are what the run paid for. Cached responses aren't counted, so run the experiment with `--no-cache` when its full cost matters.

Targets (SPEC §13.4): Recall@5 ≥ 0.85, groundedness ≥ 4, refusal accuracy ≥ 0.9.

## Recording an experiment

```bash
# 1. Commit first: a run with uncommitted changes can't be recorded.
dotnet run --project src/DocsRag.Evals -- retrieval
dotnet run --project src/DocsRag.Evals -- answers --no-cache

# 2. Add the row. Reads the two files only, no Azure calls.
dotnet run --project src/DocsRag.Evals -- record --name "M1 baseline" \
  --retrieval artifacts/evals/<run>/retrieval.json \
  --answers artifacts/evals/<run>/answers.json \
  --cost 0.42
```

`record` refuses two runs that don't belong together: a different commit, index, retriever or dataset version. `--cost` is entered by hand from the token counts and the current Azure prices, because prices change and the runner doesn't know them (cost tracking is #39).
