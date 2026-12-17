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

## Checks

`tests/DocsRag.UnitTests/Evals/EvalDatasetTests.cs` runs with the unit tests and checks that:

- every line parses, IDs are unique, and the sets have at least 50 and at least 10 questions
- answerable questions have sources and a reference answer; unanswerable questions have neither
- every expected source points to an existing file and an existing heading path in the corpus
- no question copies 8 or more consecutive words from its sources
