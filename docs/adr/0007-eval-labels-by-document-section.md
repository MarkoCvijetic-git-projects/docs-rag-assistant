# ADR-0007: Eval datasets label expected sources by document section, not by chunk

- **Status:** Accepted
- **Date:** 2026-12-17
- **Issue:** #14

## Context

The eval datasets (SPEC §13.1) record, for each question, where the answer is in the corpus. Retrieval metrics (#15) compare that label with the chunks the retriever returns.

The obvious label would be the chunk key, but chunk keys depend on the chunking strategy. M4 replaces the fixed-size baseline with structure-aware chunking (#22). With chunk-key labels, every chunker change would invalidate the dataset, and the one comparison the evals exist for, old chunker against new chunker on the same questions, would be impossible.

The label has to stay the same however the documents are split.

## Decision

`expectedSources` holds **document sections**, written as `<corpus path>#<heading path>`:

```json
"expectedSources": ["caf/ready/considerations/sandbox-environments.md#Sandbox architecture > Networking"]
```

- **Corpus path:** the path under `corpus/`, the same name `scripts/ingest-local.cs` passes to `DocumentId.FromName`. The eval runner maps it to a document ID with that function.
- **Heading path:** the section's `HeadingPath` exactly as `MarkdownDocumentParser` produces it (headings joined with ` > `, without the H1 that repeats the title).
- **Path only, without `#`:** any part of the document counts. This is used when the answer is in the text before the first heading, or spread across the document.
- **Match rule:** a retrieved chunk hits an expected source when it belongs to the same document and its `headingPath` equals the expected heading path or starts with it followed by ` > `. A label therefore also covers its subsections.
- A question can list several sources (multi-section or multi-document answers). It is a retrieval hit if any of them is retrieved.

A unit test (`EvalDatasetTests`) parses the corpus and fails if a path or a heading path in a dataset doesn't exist. A corpus update that renames a heading breaks the build instead of silently lowering recall.

## Alternatives considered

- **Chunk keys.** Exact, but tied to one chunker. Rejected for the reason above.
- **Document only.** Survives any chunker, but is too coarse. Retrieving the right 20-page article and the wrong section would count as a hit.
- **Quoted answer span (character offsets or a text snippet).** The most precise and also chunker-independent, but costly to write by hand for every question, and brittle when the corpus is regenerated. Worth revisiting if section-level labels turn out to be too coarse.

## Consequences

- ✅ The same dataset measures the fixed-size baseline and every later chunking strategy, so before/after numbers in M4 are comparable
- ✅ Labels are readable and reviewable in a PR, and the test checks them against the corpus
- ⚠️ The fixed-size baseline gives each chunk the heading path of the section where the chunk *starts*. A chunk that starts in the previous section and contains the expected one counts as a miss, so section-level recall understates the baseline a little. #15 should report recall at **document level** and at **section level**, so this effect is visible.
- ⚠️ A corpus update that renames headings needs a dataset update. The test points to every broken label.
