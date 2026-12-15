# ADR-0006: Microsoft Cloud Adoption Framework as the seed corpus

- **Status:** Accepted
- **Date:** 2026-12-15
- **Issue:** #8

## Context

The assistant needs a realistic body of documentation to index, to demo, and to build the `msdocs-qa` and `unanswerable` eval sets on (SPEC §13). The corpus must be:

- **one bounded topic** that the author knows well enough to write questions with reference answers and to judge answers (the author's background is Azure architecture, exam AZ-305)
- **reproducible**: the same input every time, so eval results before and after a change are comparable (FR-17)
- **structured like internal documentation**: headings, lists, tables, cross-links, so chunking by section is tested on realistic input
- **licensed for reuse in a public repo**, with no personal data (ADR-0005 relies on that for Global Standard)
- **a few hundred files**: enough for retrieval to be non-trivial, small enough for AI Search Free (50 MB) in M1

## Decision

Use the **Microsoft Cloud Adoption Framework** docs (`MicrosoftDocs/cloud-adoption-framework`, CC BY 4.0) at a **pinned commit**, cleaned into plain Markdown by `scripts/fetch-corpus.cs` and committed to `corpus/caf/` (190 articles, about 2.4 MB).

- Each file keeps `title` and `description`, and gains `source_url`, `source_commit` and `license` in its front matter. Ingestion can show `source_url` in citations.
- Learn-only syntax is converted or removed: `:::image:::` becomes its alt text, `[!INCLUDE]` is inlined, callouts become `**Note:**`, tab titles become bold lines (so each file has one H1), zone markers, HTML comments and anchors are removed, and every link becomes an absolute `learn.microsoft.com` URL.
- The output is committed, so indexing and evals need no network and the diff of a corpus update can be reviewed in a PR. The script regenerates the same bytes from the same commit.

## Alternatives considered

- **Azure Architecture Center or Well-Architected Framework.** The closest match to AZ-305, but their source repositories are no longer public on GitHub.
- **A hand-picked slice of `MicrosoftDocs/azure-docs`** (Site Recovery, Resource Manager, Policy…). Closer to the AZ-305 skills outline, but the repository is about 27 GB, the slice needs manual curation, and many articles are assembled from INCLUDE files.
- **Azure Functions or ASP.NET Core docs.** Good structure, but a topic the author would know less deeply than architecture, so eval questions and judgments would be weaker.

## Consequences

- ✅ Questions such as "how should IP address space be planned across regions?" or "what belongs in a platform landing zone?" have clear answers in the corpus, and the author can judge them
- ✅ Reproducible: commit SHA in the script, in every file and in eval results
- ✅ Covers AZ-305 identity, governance, networking and migration topics; it does **not** cover business continuity or data storage in depth, so `unanswerable` questions can be drawn from those areas
- ⚠️ CAF is guidance prose, with little step-by-step procedure or code. Chunking and retrieval are tested on prose and tables, not on code-heavy docs
- ⚠️ CC BY 4.0 requires attribution and a note of changes: see `corpus/README.md`
- ⚠️ Moving to a newer commit changes the corpus, so eval baselines must be re-run (and recorded) after an update
