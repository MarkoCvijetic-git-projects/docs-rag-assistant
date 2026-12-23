# evals

Datasets for measuring retrieval and answer quality (SPEC §13). The eval runner (`src/DocsRag.Evals`, #15 and #16) reads them; results go to `docs/evals/` (#17).

## Datasets

| File | Questions | Content |
|---|---|---|
| [`datasets/msdocs-qa-v1.jsonl`](datasets/msdocs-qa-v1.jsonl) | 62 | Questions over the Cloud Adoption Framework corpus (`corpus/caf/`), each with expected sources and a reference answer |
| [`datasets/unanswerable-v1.jsonl`](datasets/unanswerable-v1.jsonl) | 13 | Questions the corpus does not answer. The expected behaviour is the refusal |

The version is part of the file name. A dataset file doesn't change after an eval baseline has been recorded against it: a changed or extended set becomes `-v2`, so results recorded against `-v1` stay comparable. Fixes that don't change meaning (typos, a heading renamed by a corpus update) are the exception.

## Record format

One JSON object per line:

```json
{"id":"msdocs-009","question":"Which policies keep a sandbox network cut off from the rest of the company network?","expectedSources":["caf/ready/considerations/sandbox-environments.md#Sandbox architecture > Networking"],"referenceAnswer":"...","userGroups":["everyone"],"shouldAnswer":true,"tags":["ready","sandbox","networking","single-section"]}
```

| Field | Meaning |
|---|---|
| `id` | Stable ID: `msdocs-NNN` or `unans-NNN`. Results refer to questions by ID |
| `question` | The question as a user would ask it |
| `expectedSources` | Where the answer is: `<corpus path>#<heading path>`, or only `<corpus path>` for the whole document ([ADR-0007](../docs/adr/0007-eval-labels-by-document-section.md)). Empty for unanswerable questions |
| `referenceAnswer` | A short correct answer, for the LLM judge's correctness and equivalence metrics. `null` for unanswerable questions |
| `userGroups` | Groups of the asking user. `everyone` until the company corpus and security trimming (#28, #29) |
| `shouldAnswer` | `true`: the assistant must answer and cite. `false`: it must refuse |
| `tags` | Topic (`ready`, `govern`, `migration`, ...) and kind, for slicing results (see below) |

Kind tags in `msdocs-qa`:

- `single-section`: the answer is in one section
- `multi-section`: the answer spans several sections of one document
- `multi-doc`: the answer needs two documents
- `document`: the answer is in the document's introduction (text before the first heading), so the label has no heading path
- `table`: the answer is in a table, which the chunker and the prompt have to keep readable

Kind tags in `unanswerable`:

- `out-of-domain`: nothing to do with the corpus (a recipe, a sports result)
- `near-domain`: an Azure or cloud question the corpus doesn't cover (prices, another cloud, exact product limits, step-by-step procedures). These are the hard ones: the retriever finds related chunks and the model knows the answer from training, so it is tempted to answer anyway
- `false-premise`: asks about something that doesn't exist (a certification, a service, a future event)

## How the questions were written

The questions were written by an AI assistant (Claude) that read the corpus section by section. The author reviews them before the baseline is recorded (#17). The rules:

1. **Paraphrase, don't copy.** A question written with the document's own words is easy for keyword and vector search, so retrieval scores would look better than for real users. Questions use the words a user would use ("How deep should our management group tree be?"), not the heading or the sentence that answers them. A unit test enforces this: no question may share a run of 8 or more words with its expected sources.
2. **One verifiable fact or recommendation per question**, so the reference answer is short and a judge can decide whether an answer matches it.
3. **Spread across the corpus:** landing zone design, governance, migration, management, security, AI, AI agents, sovereignty and strategy.
4. **Mixed difficulty:** single section, several sections, two documents, tables, and answers in a document introduction.
5. **Unanswerable questions are plausible.** Most are near-domain, because an out-of-domain refusal is easy and says little about the system.
6. **Unanswerable means not in the corpus**, checked by searching the corpus for the key terms, even if the answer is common knowledge. The assistant must answer from the documents, not from what the model knows.

An LLM could generate questions from chunks automatically. That was not done here: generated questions tend to reuse the chunk's wording (rule 1), and they would come from the same baseline chunks that the evals are meant to compare.

## Running the retrieval eval

```bash
# Needs the dev resources with the corpus indexed (README: ingest-local) and `az login`.
export DOCSRAG_OPENAI_ENDPOINT="<openaiEndpoint>"
export DOCSRAG_SEARCH_ENDPOINT="<searchEndpoint>"
dotnet run --project src/DocsRag.Evals -- retrieval
```

Run it from the repository root. Options: `--dataset <path>` (default `evals/datasets/msdocs-qa-v1.jsonl`), `--out <folder>`, and `--chunker <label>`, which describes how the index was built. The runner can't read that from the index. `DOCSRAG_INDEX` selects the index (default `chunks-v1`).

Each answerable question goes through the same `IRetriever` as the API, asking for the top 10 chunks as a user in the `everyone` group. The run writes `retrieval.json` (every question with its ranked chunks) and `retrieval.md` (summary tables and the list of misses) to `artifacts/evals/<timestamp>-retrieval-<dataset>/`, a git-ignored folder. Results worth keeping are added to [`docs/evals/`](../docs/evals/README.md) with the `record` command. Each run records the git commit (and whether there were uncommitted changes), the dataset's SHA-256, the index, chunker, retriever, embedding model and the embedding tokens used.

### Retrieval metrics

Relevance is binary: a retrieved chunk is relevant if it matches an expected source (ADR-0007). Every metric is computed twice:

- **Document level:** the chunk is from an expected document
- **Section level:** the chunk's heading path is the expected section or one of its subsections

The gap between the two shows how often retrieval finds the right article but the wrong part of it. With the fixed-size baseline, it also includes chunks that contain the right text but carry the heading of the section they start in.

| Metric | Per question | Reported |
|---|---|---|
| Recall@k (k = 1, 3, 5, 10) | 1 if any expected source is in the top k, else 0 | Share of questions |
| MRR | 1 / rank of the first relevant chunk, 0 if none in the top 10 | Mean |
| nDCG@10 | Discounted gain of the ranking, divided by the gain of the ideal ranking | Mean |

Recall@k here is the "hit rate" form that SPEC §13.2 describes: did retrieval find the answer at all. Most questions have one expected source, so for them it equals classic recall. For nDCG each expected source earns its gain once, at the first chunk that matches it. A section split into three chunks is one relevant item, not three, so nDCG doesn't change meaning when the chunker changes.

## Running the answer eval

```bash
# Also needs the `judge` deployment (ADR-0008, infra/README.md).
dotnet run --project src/DocsRag.Evals -- answers
```

Every question of `msdocs-qa-v1` and `unanswerable-v1` goes through the same `AskQuestionHandler` as the API, with its default options (top 5, reasoning effort low). Options: `--dataset <path>` (repeatable), `--out <folder>`, `--no-cache`. `DOCSRAG_CHAT_DEPLOYMENT` and `DOCSRAG_JUDGE_DEPLOYMENT` select the deployments (default `chat` and `judge`). The run writes `answers.json` and `answers.md` to `artifacts/evals/<timestamp>-answers/`.

### Answer metrics

**Refusal accuracy** needs no judge. Each question gets one verdict:

| Verdict | Should answer | Answered |
|---|---|---|
| `Answered` | yes | yes |
| `Refused` | no | no |
| `FalseRefusal` | yes | no: the documents have the answer, the user doesn't get it |
| `UnwarrantedAnswer` | no | yes: the answer can only come from the model's training, not the documents |

"Answered" means the outcome is `Answered`: an answer with at least one valid citation. `Refused`, `Uncited` and `NoSources` all reach the user as the refusal sentence. Accuracy is the share of correct verdicts. The false refusal rate is over the answerable questions and the unwarranted answer rate over the unanswerable ones, so each says how often that error happens.

**Judge scores** cover the answerable questions that were answered. The judge is `gpt-5.5` ([ADR-0008](../docs/adr/0008-llm-judge-model.md)):

| Metric | Compares | Scale |
|---|---|---|
| Groundedness | The answer with the sources it was written from | 1 to 5 |
| Relevance | The answer with the question | 1 to 5 |
| Equivalence | The answer with `referenceAnswer` | 1 to 5 |
| Completeness | Whether the answer covers everything in `referenceAnswer` | 1 to 5 |
| Citation accuracy | Each `[n]` with the sentence that cites it: does source n support it? | Share of all checked citations |

The first four are evaluators from `Microsoft.Extensions.AI.Evaluation.Quality`. Citation accuracy is a small custom evaluator (`CitationAccuracyEvaluator`), because the library has none: it splits the answer into sentences and sends every (sentence, cited source) pair to the judge in one call.

### Response caching

Answers and judge responses are cached in `artifacts/evals/aieval/` (git-ignored) for 14 days. A rerun with the same prompt, sources and deployment reuses them, so it costs nothing and gives the same scores. The token counts in the report are only what the run actually paid for. The cache key holds the deployment name, not the model behind it, so run with `--no-cache` after changing a deployment's model.

## Checks

`tests/DocsRag.UnitTests/Evals/EvalDatasetTests.cs` runs with the unit tests and checks that:

- every line parses, IDs are unique, and the sets have at least 50 and at least 10 questions
- answerable questions have sources and a reference answer; unanswerable questions have neither
- every expected source points to an existing file and an existing heading path in the corpus
- no question copies 8 or more consecutive words from its sources
